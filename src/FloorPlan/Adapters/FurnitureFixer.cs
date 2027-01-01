using System;
using System.Collections.Generic;
using System.Linq;
using ExiledToolkit;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using UnityEngine;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Puts the loaded home's furniture right after its spots changed: a piece away from where its spot now is moves there
/// with the game's relocation (the one the Layout screen's install plan uses), and a piece that no longer fits its
/// spot is sent away (see <see cref="Displacement"/>) and taken down the way the game returns furniture to a package,
/// with what it held dropped where it stood. Only spots a layout touches are looked at, and only at home.
///
/// A piece someone is using is never moved: it waits, and the fix runs again once an action ends (ActionManager's
/// RemoveAction), never on a timer. What one edit did is told in one message when the edit closes.
///
/// A spot made for one piece goes away once it has none. The game's relocation, its move (DoRelocate), its take down
/// (AE_DisableFurniture's DemolishFurniture), the end of any action and leaving the Layout screen each start a look at all
/// of those spots a moment later (see <see cref="EmptySpots"/>). A spot an install or a move is on its way to stays. None
/// of the four hooked methods has a relative jump or call in its first 14 bytes.
/// </summary>
internal sealed class FurnitureFixer
{
    private const string Reason = "FloorPlan";

    private static PatchKit? _hooks;

    private readonly LiveSpots _live;
    private readonly Action<string> _log;
    private readonly Action<string> _error;
    private readonly Func<string, bool>? _removeSpot;
    private readonly HashSet<string> _reported = new();
    private readonly EmptySpots _empty = new();
    private readonly HashSet<long> _waiting = new();
    private FixTally _unreported = new();
    private bool _isRetryDue;
    private bool _isLookDue;
    private double? _nextLook;
    private bool _mayDisplaceOnRetry;

    /// <param name="removeSpot">Takes a spot made for one piece out (LiveSpots). Without it those spots are never removed.</param>
    public FurnitureFixer(LiveSpots live, Action<string> log, Action<string> error, Func<string, bool>? removeSpot = null)
    {
        _live = live;
        _log = log;
        _error = error;
        _removeSpot = removeSpot;
        Active = this;
    }

    /// <summary>The fixer the hooks report to.</summary>
    public static FurnitureFixer? Active { get; private set; }

    public static void Apply(PatchKit hooks)
    {
        _hooks = hooks;
        hooks.Patch(typeof(FurnitureFixer), typeof(ActionManager), nameof(ActionManager.RemoveAction), postfix: nameof(AfterActionEnded),
            consequence: "furniture that was in use when its spot changed stays where it is until the next change");
        hooks.Patch(typeof(FurnitureFixer), typeof(InstallPlanManager), nameof(InstallPlanManager.RelocateFurniture), postfix: nameof(AfterSpotLeft),
            consequence: "a spot made for one piece stays after its piece is moved away");
        hooks.Patch(typeof(FurnitureFixer), typeof(InstallPlanManager), nameof(InstallPlanManager.DoRelocate), postfix: nameof(AfterSpotLeft),
            consequence: "a spot made for one piece stays after its piece is moved away");
        hooks.Patch(typeof(FurnitureFixer), typeof(AE_DisableFurniture), nameof(AE_DisableFurniture.DemolishFurniture), postfix: nameof(AfterSpotLeft),
            consequence: "a spot made for one piece stays after its piece is packed up");
    }

    /// <summary>
    /// Moves furniture with its spots, and sends away what no longer fits when <paramref name="mayDisplace"/>. A pass
    /// with <paramref name="mayDisplace"/> also shows the message for everything done since the last one, so an edit
    /// shows one message however many changes it had.
    /// </summary>
    public void Fix(bool mayDisplace)
    {
        try
        {
            if (LoadedHome() is { } game) Run(game, mayDisplace);

            LookForEmptySpots();
        }
        catch (Exception ex)
        {
            ReportOnce("checking the furniture on changed spots", ex);
        }

        if (mayDisplace) ShowReport();
    }

    /// <summary>
    /// Tries the waiting pieces again after an action ended, and clears out empty one-piece spots once one is due to go.
    /// Cheap when nothing is due, so the plugin's per frame update may call it.
    /// </summary>
    public void RetryIfDue()
    {
        if (_isRetryDue)
        {
            _isRetryDue = false;

            if (_waiting.Count > 0) Fix(_mayDisplaceOnRetry);
        }

        if (_isLookDue || (_nextLook is { } next && Time.unscaledTimeAsDouble >= next)) SweepSpots();
    }

    /// <summary>Forgets every waiting piece, spot and message. Called at every start of play.</summary>
    public void Forget()
    {
        _empty.Clear();
        _waiting.Clear();
        _unreported = new FixTally();
        _isRetryDue = false;
        _isLookDue = false;
        _nextLook = null;
    }

    private void Run(Game game, bool mayDisplace)
    {
        var placed = Read(game);
        var fixes = FurnitureFixes.Plan(placed.Values, mayDisplace);

        _waiting.Clear();

        foreach (var fix in fixes)
        {
            if (fix.Kind == FixKind.Wait)
            {
                _waiting.Add(fix.Id);
                _log($"furniture on {fix.Slot} is in use, so it waits");

                continue;
            }

            if (game.Agents.GetAgent(fix.Id)?.TryCast<Furniture>() is not { } furniture) continue;

            try
            {
                if (fix.Kind == FixKind.Relocate)
                {
                    if (Relocate(game, furniture, fix.Slot)) _unreported.Relocate();
                }
                else
                {
                    _unreported.Sent(Displace(game, furniture, fix.Slot));
                }
            }
            catch (Exception ex)
            {
                ReportOnce("fixing furniture", ex);
            }
        }

        _mayDisplaceOnRetry = mayDisplace;
    }

    /// <summary>Shows what was done since the last message, once.</summary>
    public void ShowReport()
    {
        var tally = _unreported;

        _unreported = new FixTally();

        if (tally.IsEmpty) return;

        _log(FixReport.Text(tally, false).Replace("\n", " "));
        Toast(FixReport.Text(tally, GameLanguage.IsChinese()), tally.Count(Destination.Kept) > 0 ? ToastKind.Warning : ToastKind.Info);
    }

    /// <summary>Looks at the one-piece spots in the next frame. The ones that stay empty for a moment are removed.</summary>
    public void LookForEmptySpots() => _isLookDue = true;

    /// <summary>
    /// Removes the one-piece spots of the loaded home that no piece stands on and none is on its way to. While the game
    /// moves several pieces at once nothing is removed, because calling that off puts every piece back on its old spot.
    /// </summary>
    private void SweepSpots()
    {
        _isLookDue = false;
        _nextLook = null;

        if (_removeSpot is not { } remove || _live.FreeSpots.Count == 0) return;

        try
        {
            if (LoadedHome() is not { } game || !_live.IsHomeReady) return;
            if (game.World._InstallPlanManager is not { } plans) return;

            if (plans._IsBatchLayoutActive_k__BackingField)
            {
                _nextLook = Time.unscaledTimeAsDouble + EmptySpots.Wait;

                return;
            }

            if (PendingPlace.Aims() is not { } aims) return;

            var here = _live.FreeSpotsHere();

            // The spots can be in another home. With none here there is nothing to sweep, so the furniture isn't read.
            if (here.Count == 0)
            {
                _empty.Clear();
                _nextLook = null;

                return;
            }

            if (game.Agents.GetAllFurnitures() is not { } all) return;

            var used = new HashSet<string>(StringComparer.Ordinal);

            // Hidden pieces count too: a piece that was packed up is gone from this list, not hidden.
            foreach (var furniture in all)
            {
                if (furniture != null && AgentTools.GetAgentComponent<SlotComponent>(furniture)?._SlotName_k__BackingField is { } name) used.Add(name);
            }

            foreach (var name in _empty.Sweep(here, Time.unscaledTimeAsDouble, used.Contains, aims.Has, remove))
                _log($"spot {name} has no piece left, so it was removed");

            _nextLook = _empty.NextLook;
        }
        catch (Exception ex)
        {
            ReportOnce("removing an empty spot", ex);
        }
    }

    private static void AfterActionEnded()
    {
        if (Active is not { } fixer) return;

        fixer._isRetryDue |= fixer._waiting.Count > 0;
        fixer._isLookDue |= fixer._live.FreeSpots.Count > 0;
    }

    private static void AfterSpotLeft() => Active?.LookForEmptySpots();

    /// <summary>The furniture on spots a layout touches, by agent id.</summary>
    private Dictionary<long, PlacedFurniture> Read(Game game)
    {
        var placed = new Dictionary<long, PlacedFurniture>();
        var all = game.Agents.GetAllFurnitures();
        var slots = game.Config._mapSlotByName;
        var designs = game.Config._Config_Furniture_Dict;

        if (all == null || slots == null || designs == null) return placed;

        foreach (var furniture in all)
        {
            if (furniture == null || !furniture._IsShow_k__BackingField) continue;

            var slot = AgentTools.GetAgentComponent<SlotComponent>(furniture);

            if (slot == null || slot._SlotType_k__BackingField != PosType.Building) continue;

            var name = slot._SlotName_k__BackingField;

            if (string.IsNullOrEmpty(name) || !_live.IsTouched(name)) continue;

            var configId = furniture.AgentConfigId;
            var type = designs.TryGetValue(configId, out var design) && design != null ? design._SlotType_k__BackingField : 0;
            var exists = slots.ContainsKey(name) && !_live.IsElsewhere(name);
            var spotType = game.Config.GetMapSlotTypeByName(name);
            var isRoomAllowed = game.Config.IsFurnitureRoomAllowed(configId, name);
            var isMadeForSpot = type == spotType && game.Config.IsFurnitureAllowedOnSlot(configId, name) && isRoomAllowed;
            var fits = exists && MoveRules.MayPlace(isMadeForSpot, name, spotType, configId, type, isRoomAllowed, MovePatches.IsAnySpot);
            var spot = exists && _live.IsMoved(name) ? SpotPose(game.Map, name) : null;

            placed[furniture.InstanceId] = new PlacedFurniture(furniture.InstanceId, name, type, exists, fits, PoseOf(furniture), spot, IsInUse(game, furniture));
        }

        return placed;
    }

    /// <summary>Whether someone is using the piece or something on it right now.</summary>
    private static bool IsInUse(Game game, Furniture furniture)
    {
        if (game.World._ActionManager is not { } actions) return false;
        if (actions.IsFurnitureInAction(furniture.InstanceId)) return true;

        foreach (var child in OnTopOf(game, furniture))
        {
            if (actions.IsFurnitureInAction(child.InstanceId)) return true;
        }

        return false;
    }

    private static bool Relocate(Game game, Furniture furniture, string slot)
    {
        var positions = game.Map._BuildingNodeMap_k__BackingField;
        var rotations = game.Map._BuildingNodeRotationMap_k__BackingField;

        if (positions == null || !positions.TryGetValue(slot, out var position)) return false;
        if (rotations == null || !rotations.TryGetValue(slot, out var rotation)) rotation = Quaternion.identity;

        var children = game.World._SubSlotManager?.CollectChildren(furniture);
        var plans = game.World._InstallPlanManager;

        if (plans == null) return false;

        plans.RelocateFurniture(furniture, slot, position, rotation);

        if (children != null && children.Count > 0) plans.RelocateChildren(children, slot);

        return true;
    }

    /// <summary>
    /// Sends the piece away, what sits on it first. When any of that has to stay, or the game says the piece cannot be
    /// taken down now (it is in use, say), it stays. The game also refuses a piece while things sit on it, so that one
    /// reason is asked about only after they are gone; any other reason keeps the piece and everything on it.
    /// </summary>
    private Destination Displace(Game game, Furniture furniture, string slot)
    {
        // A piece that has no package can't be handed over, so it goes back with everything on it and in it.
        if (PackageItems(game.Config, furniture.AgentConfigId).Count == 0 && ReturnToFirstPlace(game, furniture))
        {
            _log($"furniture {furniture.AgentConfigId} on {slot} no longer fits: sent back to where it first stood");

            return Destination.FirstPlace;
        }

        if (BusyTip(game, furniture) is { } busy)
        {
            _log($"furniture {furniture.AgentConfigId} on {slot} stays with what sits on it: the game will not take it down now ({busy})");

            return Destination.Kept;
        }

        foreach (var child in OnTopOf(game, furniture))
        {
            if (Displace(game, child, slot) == Destination.Kept) return Destination.Kept;
        }

        if (AE_DisableFurniture.TryGetDemolishBlockTip(furniture, out var tip))
        {
            _log($"furniture {furniture.AgentConfigId} on {slot} stays: the game will not take it down now ({tip})");

            return Destination.Kept;
        }

        var configId = furniture.AgentConfigId;
        var dye = furniture._DyeSlot_k__BackingField;
        var position = AgentTools.GetAgentComponent<TransformComponent>(furniture)?.Position ?? Vector3.zero;
        var item = Displacement.ItemFor(PackageItems(game.Config, configId), game.Config.GetDyedPackageSlot, dye);

        // Emptied before its package is handed over: a piece that can't be emptied has to stay, or what it holds is lost.
        if (!DropContents(game, furniture, position))
        {
            _log($"furniture {configId} on {slot} stays: what it holds could not be put on the floor");

            return Destination.Kept;
        }

        var where = Displacement.Deliver(new Targets(game, position, _log, ReportOnce), configId, dye, item);

        if (where == Destination.Kept)
        {
            _log($"furniture {configId} on {slot} stays: nothing would take it");

            return where;
        }

        TakeDown(game, furniture, configId, where);
        _log($"furniture {configId} (color {dye}) on {slot} no longer fits: sent to {where}");

        return where;
    }

    /// <summary>
    /// Why the game will not take the piece down now, or something on it, or null when it will. Asked of all of them before
    /// any is sent away, so a piece that has to stay keeps everything on it.
    /// </summary>
    private static string? BusyTip(Game game, Furniture furniture)
    {
        if (IsBlockedByMoreThanWhatSitsOnIt(furniture, out var tip)) return tip;

        foreach (var child in OnTopOf(game, furniture))
        {
            if (BusyTip(game, child) is { } busy) return busy;
        }

        return null;
    }

    private static List<Furniture> OnTopOf(Game game, Furniture furniture)
    {
        var found = game.World._SubSlotManager?.CollectChildren(furniture);
        var children = new List<Furniture>();

        if (found == null) return children;

        for (var i = 0; i < found.Count; i++)
        {
            if (found[i] is { } child) children.Add(child);
        }

        return children;
    }

    private static bool IsBlockedByMoreThanWhatSitsOnIt(Furniture furniture, out string tip)
    {
        var isBlocked = AE_DisableFurniture.TryGetDemolishBlockTip(furniture, out var said);

        tip = said ?? "";

        return isBlocked && tip != GameKey.Text_Furniture_RemoveBlocked_SubSlotOccupied;
    }

    /// <summary>
    /// The game's take-down. Its package is already delivered by now, so a piece still standing afterwards means
    /// the player has two of it: that is reported as an error, never silently.
    /// </summary>
    private void TakeDown(Game game, Furniture furniture, int configId, Destination where)
    {
        var id = furniture.InstanceId;

        try
        {
            AE_DisableFurniture.DemolishFurniture(furniture);
        }
        catch (Exception ex)
        {
            ReportOnce("taking furniture down", ex);
        }

        if (game.Agents.GetAgent(id) is { } left && left.TryCast<Furniture>() is { _IsShow_k__BackingField: true })
            _error($"furniture {configId} was sent to {where} but the game did not take it down, so there may be two of it now");
    }

    /// <summary>
    /// What a storage piece holds goes on the floor where it stood, as the game does when it packs one up. False when
    /// something may still be in it.
    /// </summary>
    private bool DropContents(Game game, Furniture furniture, Vector3 position)
    {
        try
        {
            if (!game.Config._Config_Furniture_Dict.TryGetValue(furniture.AgentConfigId, out var design) || design == null || design._BagId_k__BackingField <= 0) return true;

            var items = game.World._ItemManager?.GetItemDataList(furniture.InstanceId);
            var drops = game.World._DropItemManager;

            if (items == null) return true;
            if (drops == null) return items.Count == 0;

            var ids = new List<long>();

            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is { } item) ids.Add(item.InstanceId);
            }

            var isEmpty = true;

            foreach (var id in ids) isEmpty &= drops.DropItemFromBagAt(id, position, furniture._MapConfigId_k__BackingField);

            return isEmpty;
        }
        catch (Exception ex)
        {
            ReportOnce("dropping what furniture held", ex);

            return false;
        }
    }

    private static List<int> PackageItems(ConfigManager config, int furnitureConfigId)
    {
        var found = config.GetFurniturePackageItemIds(furnitureConfigId);
        var ids = new List<int>();

        if (found == null) return ids;

        for (var i = 0; i < found.Count; i++) ids.Add(found[i]);

        return ids;
    }

    /// <summary>
    /// Sends the furniture the game can't move by itself back to where the game first put it, and gets every piece off
    /// the spots made for one piece: back to its first place, or packed up when that is taken. Without Floor Plan nobody
    /// could move a fixture off the spot it stands on, and the game would load a piece on a spot it no longer has. A
    /// fixture whose first place is taken stays.
    /// </summary>
    public void SendFixturesBack()
    {
        try
        {
            if (LoadedHome() is not { } game || game.Agents.GetAllFurnitures() is not { } all) return;

            var fixtures = new List<Furniture>();

            foreach (var furniture in all)
            {
                if (furniture == null || !furniture._IsShow_k__BackingField) continue;
                if (MovePatches.Row(game.Config, furniture.AgentConfigId) is not { } row) continue;
                if (!MoveRules.NeedsFirstPlace(row._SlotType_k__BackingField, MovePatches.HasMoveButton(row))) continue;
                if (AgentTools.GetAgentComponent<SlotComponent>(furniture) is { _SlotType_k__BackingField: PosType.Building }) fixtures.Add(furniture);
            }

            foreach (var furniture in fixtures)
            {
                if (ReturnToFirstPlace(game, furniture)) _log($"furniture {furniture.AgentConfigId} went back to where it first stood");
            }

            LeaveFreeSpots(game);
        }
        catch (Exception ex)
        {
            ReportOnce("sending fixtures back", ex);
        }
    }

    /// <summary>Whether one piece may go back to where the game first put it, for the Put back button.</summary>
    public PutBackResult CanPutBack(long furnitureId)
    {
        try
        {
            if (LoadedHome() is not { } game || game.Agents.GetAgent(furnitureId)?.TryCast<Furniture>() is not { } furniture) return PutBackResult.NoFirstPlace;

            return CanPutBack(game, furniture);
        }
        catch (Exception ex)
        {
            ReportOnce("checking where a piece first stood", ex);

            return PutBackResult.NoFirstPlace;
        }
    }

    /// <summary>Puts one piece back where the game first put it, or says why it can't, like its first place being taken.</summary>
    public PutBackResult PutBack(long furnitureId)
    {
        try
        {
            if (LoadedHome() is not { } game || game.Agents.GetAgent(furnitureId)?.TryCast<Furniture>() is not { } furniture) return PutBackResult.NoFirstPlace;

            var allowed = CanPutBack(game, furniture);

            if (allowed != PutBackResult.Allowed) return allowed;
            if (!ReturnToFirstPlace(game, furniture)) return PutBackResult.Failed;

            _log($"furniture {furniture.AgentConfigId} was put back where it first stood");
            LookForEmptySpots();

            return PutBackResult.Allowed;
        }
        catch (Exception ex)
        {
            ReportOnce("putting a piece back", ex);

            return PutBackResult.Failed;
        }
    }

    private PutBackResult CanPutBack(Game game, Furniture furniture)
    {
        var places = FirstPlacesOf(game);
        var self = places.Pieces.Find(piece => piece.Id == furniture.InstanceId);

        if (self == null) return PutBackResult.NoFirstPlace;

        var row = places.Matched.TryGetValue(self.Id, out var found) ? found : null;

        return FirstPlaces.MayPutBack(self, row, places.Pieces, IsInUse(game, furniture));
    }

    /// <summary>Gets every piece off the spots made for one piece, before Floor Plan is removed.</summary>
    private void LeaveFreeSpots(Game game)
    {
        var onFreeSpots = new Dictionary<long, Furniture>();
        var pieces = new List<StandingPiece>();

        foreach (var piece in Standing(game))
        {
            if (!FreeSpotName.IsFree(piece.Slot) || game.Agents.GetAgent(piece.Id)?.TryCast<Furniture>() is not { } furniture) continue;

            onFreeSpots[piece.Id] = furniture;
            pieces.Add(piece);
        }

        if (pieces.Count == 0) return;

        var stuck = UninstallExits.Run(pieces, piece => ReturnToFirstPlace(game, onFreeSpots[piece.Id]), piece => PackUp(game, onFreeSpots[piece.Id], piece.Slot));

        foreach (var piece in stuck) _error($"furniture {piece.FurnitureId} on {piece.Slot} could not be moved or packed up, so it will be lost without Floor Plan");

        LookForEmptySpots();
        ShowReport();
    }

    private bool PackUp(Game game, Furniture furniture, string slot)
    {
        var where = Displace(game, furniture, slot);

        _unreported.Sent(where);

        return where != Destination.Kept;
    }

    /// <summary>
    /// Moves a piece to its own place in Config_GuidanceFurniture, the table the game furnishes a new home from. False
    /// when it has none, stands there already, or another piece stands there.
    /// </summary>
    private static bool ReturnToFirstPlace(Game game, Furniture furniture)
    {
        if (game.World._InstallPlanManager is not { } plans || AgentTools.GetAgentComponent<SlotComponent>(furniture) is not { } slot) return false;

        var places = FirstPlacesOf(game);

        if (places.Pieces.Find(piece => piece.Id == furniture.InstanceId) is not { } self) return false;
        if (!places.Matched.TryGetValue(self.Id, out var match) || FirstPlaces.MayPutBack(self, match, places.Pieces, false) != PutBackResult.Allowed) return false;
        if (!places.Rows.TryGetValue(match.RowId, out var first)) return false;

        var point = match.Point;
        var isSpot = first._PosType_k__BackingField == (int)PosType.Building;
        Vector3 position;
        Quaternion rotation;

        if (isSpot)
        {
            if (plans.FindCellOccupant(point, furniture.InstanceId) != null || !game.Config.TryGetSlotPose(point, out position, out rotation)) return false;
        }
        else if (!game.Config.TryGetMapNodePose(point, out position, out rotation))
        {
            return false;
        }

        var children = game.World._SubSlotManager?.CollectChildren(furniture);

        plans.RelocateFurniture(furniture, point, position, rotation);

        if (children != null && children.Count > 0) plans.RelocateChildren(children, point);
        if (isSpot) return true;

        // The move treats every place as a spot. This one is a fixed point, which has no floor of its own either.
        slot._SlotType_k__BackingField = (PosType)first._PosType_k__BackingField;
        furniture.SetMapConfigId(first._MapPointID_k__BackingField);

        return true;
    }

    /// <summary>
    /// The home's first places and which piece each belongs to. Worked out again on every call from where the pieces
    /// stand, so nothing is saved (see <see cref="FirstPlaces"/>).
    /// </summary>
    private static HomeFirstPlaces FirstPlacesOf(Game game)
    {
        var rows = HomeRows(game);
        var pieces = Standing(game);
        var distinct = FirstPlaces.Distinct(rows.Values.Select(row => row.Place));

        return new HomeFirstPlaces(pieces, FirstPlaces.Match(pieces, distinct), rows.ToDictionary(entry => entry.Key, entry => entry.Value.Row));
    }

    /// <summary>The rows of the home in use, or of every home, by row id.</summary>
    private static Dictionary<int, (FirstPlaceRow Place, Config_GuidanceFurniture Row)> HomeRows(Game game)
    {
        var found = new Dictionary<int, (FirstPlaceRow, Config_GuidanceFurniture)>();

        if (game.Config._Config_GuidanceFurniture_Dict is not { } rows) return found;

        var home = ChallengeHomeRules.GetCurrentHomeId();

        foreach (var entry in rows)
        {
            if (entry.Value is not { } row || row._PosPoint_k__BackingField is not { Length: > 0 } point) continue;
            if (row._PlayerSelectId_k__BackingField != 0 && row._PlayerSelectId_k__BackingField != home) continue;
            if (!game.Agents.IsHomeMap(row._MapPointID_k__BackingField)) continue;

            var isSpot = row._PosType_k__BackingField == (int)PosType.Building;
            var hasPose = isSpot ? game.Config.TryGetSlotPose(point, out var position, out var rotation) : game.Config.TryGetMapNodePose(point, out position, out rotation);
            var at = hasPose ? ToPose(position, rotation) : (Pose?)null;

            found[entry.Key] = (new FirstPlaceRow(entry.Key, row._FurnitureId_k__BackingField, point, at), row);
        }

        return found;
    }

    /// <summary>Every piece shown in the home, with the spot or point it is on.</summary>
    private static List<StandingPiece> Standing(Game game)
    {
        var pieces = new List<StandingPiece>();

        if (game.Agents.GetAllFurnitures() is not { } all) return pieces;

        foreach (var furniture in all)
        {
            if (furniture == null || !furniture._IsShow_k__BackingField) continue;
            if (AgentTools.GetAgentComponent<SlotComponent>(furniture)?._SlotName_k__BackingField is not { Length: > 0 } slot) continue;

            pieces.Add(new StandingPiece(furniture.InstanceId, furniture.AgentConfigId, slot, PoseOf(furniture)));
        }

        return pieces;
    }

    private static Pose? SpotPose(Config_Map map, string name)
    {
        var positions = map._BuildingNodeMap_k__BackingField;
        var rotations = map._BuildingNodeRotationMap_k__BackingField;

        if (positions == null || !positions.TryGetValue(name, out var position)) return null;
        if (rotations == null || !rotations.TryGetValue(name, out var rotation)) rotation = Quaternion.identity;

        return ToPose(position, rotation);
    }

    private static Pose? PoseOf(Furniture furniture)
    {
        var transform = AgentTools.GetAgentComponent<TransformComponent>(furniture);

        return transform == null ? null : ToPose(transform.Position, transform.Rotation);
    }

    private static Pose ToPose(Vector3 position, Quaternion rotation)
    {
        var angles = rotation.eulerAngles;

        return new Pose(position.x, position.y, position.z, Pose.Angle(angles.x), Pose.Angle(angles.y), Pose.Angle(angles.z));
    }

    /// <summary>The loaded game, at home in a normal game, or null.</summary>
    private static Game? LoadedHome()
    {
        var world = GameSingleton.Existing<BattleLogicWorld>();
        var config = GameSingleton.Existing<ConfigManager>();
        var agents = world?._AgentManager;
        var role = agents?.GetLeadingRole();
        var map = config?._customCache_k__BackingField?._MapConfig_k__BackingField;

        if (world == null || config == null || agents == null || role == null || map == null) return null;
        if (!HomeCheck.IsHome()) return null;

        return new Game(world, config, agents, role, map);
    }

    private void Toast(string text, ToastKind kind)
    {
        try
        {
            if (Toasts.Show(new ToastRequest(Texts.Title.Pick(GameLanguage.IsChinese()), text) { Kind = kind }).IsNone) _log("toast not shown: " + text);
        }
        catch (Exception ex)
        {
            ReportOnce("showing a message", ex);
        }
    }

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }

    private sealed record Game(BattleLogicWorld World, ConfigManager Config, AgentManager Agents, LeadingRole Role, Config_Map Map);

    /// <summary>The pieces standing in the home, the first place each one has, and the table rows by id.</summary>
    private sealed record HomeFirstPlaces(List<StandingPiece> Pieces, Dictionary<long, FirstPlaceRow> Matched, Dictionary<int, Config_GuidanceFurniture> Rows);

    /// <summary>The game's side of each place displaced furniture can go. Each answers false when it failed.</summary>
    private sealed class Targets : IDisplaceTargets
    {
        /// <summary>Shopping bags 0 and 1, the game's two door boxes.</summary>
        private const int ShoppingBagCount = 2;

        /// <summary>The shopping bag furniture, as the game makes it when something is bought with the bag full.</summary>
        private const int ShoppingBagFurnitureId = 1024;

        private const int HoursPerDay = 24;

        private readonly Game _game;
        private readonly Vector3 _at;
        private readonly Action<string> _log;
        private readonly Action<string, Exception> _fail;

        public Targets(Game game, Vector3 at, Action<string> log, Action<string, Exception> fail)
        {
            _game = game;
            _at = at;
            _log = log;
            _fail = fail;
        }

        public bool HasBank => OptionalBank.IsInstalled(_log);

        public bool ToBank(int furnitureConfigId, int dye) => OptionalBank.Deposit(furnitureConfigId, dye, _log);

        /// <summary>A package on the free yard spot nearest the furniture, in its color, as the game packs furniture up.</summary>
        public bool ToYard(int furnitureConfigId, int dye)
        {
            try
            {
                var build = AgentTools.GetAgentComponent<BuildComponent>(_game.Role);

                if (build == null) return false;

                build.ReconcilePackagePoints(Reason);

                if (build.GetFreePackagePointCount() <= 0) return false;

                var id = build.CreateBagFurniture(furnitureConfigId, _at, false, 0);

                if (id == 0) return false;

                if (dye != 0 && _game.Agents.GetAgent(id)?.TryCast<BagFurniture>() is { } bag) bag.DyeSlot = dye;

                return true;
            }
            catch (Exception ex)
            {
                _fail("putting a package in the yard", ex);

                return false;
            }
        }

        /// <summary>The first shopping bag that takes the item, made first when the game has not made it yet.</summary>
        public bool ToShoppingBag(int packageItemId)
        {
            try
            {
                for (var box = 0; box < ShoppingBagCount; box++)
                {
                    if (_game.Agents.FindDoorBoxFurniture(box) == null && !CreateShoppingBag(box)) continue;
                    if (!Add(VehicleConfig.GetBoxOwnerId(box), packageItemId)) continue;

                    _game.Role.PushDoorBoxToRedux();

                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                _fail("putting a package in a shopping bag", ex);

                return false;
            }
        }

        /// <summary>The backpack, when it has room and carry weight left: the game's check refuses otherwise.</summary>
        public bool ToBackpack(int packageItemId)
        {
            try
            {
                return Add(_game.Role.InstanceId, packageItemId);
            }
            catch (Exception ex)
            {
                _fail("putting a package in the backpack", ex);

                return false;
            }
        }

        /// <summary>On the floor at the point where the game unloads the shopping bags, inside the front door.</summary>
        public bool ToFloor(int packageItemId)
        {
            try
            {
                var drops = _game.World._DropItemManager;

                if (drops == null) return false;

                var (hour, timeLeft) = Freshness(packageItemId);

                return drops.DropItemAtPosition(DoorPoint(), packageItemId, 1, hour, timeLeft, _game.Agents.GetHomeMapId());
            }
            catch (Exception ex)
            {
                _fail("putting a package on the floor", ex);

                return false;
            }
        }

        private Vector3 DoorPoint()
        {
            var points = _game.Map._PackageNodeMap_k__BackingField;

            if (points != null)
            {
                foreach (var point in points)
                {
                    if (VehicleConfig.IsDoorBoxUnloadPoint(point.Key)) return point.Value;
                }
            }

            return AgentTools.GetAgentComponent<TransformComponent>(_game.Role)?.Position ?? _at;
        }

        private bool CreateShoppingBag(int box)
        {
            var build = AgentTools.GetAgentComponent<BuildComponent>(_game.Role);
            var position = AgentTools.GetAgentComponent<TransformComponent>(_game.Role)?.Position ?? Vector3.zero;

            return build != null && build.CreateBagFurniture(ShoppingBagFurnitureId, position, true, box) != 0;
        }

        /// <summary>Adds one item the way the game gives one back: fresh, from this hour.</summary>
        private bool Add(long ownerId, int itemConfigId)
        {
            var items = _game.World._ItemManager;

            if (items == null) return false;

            var (hour, timeLeft) = Freshness(itemConfigId);

            return items.TryAddItemToBag(ownerId, itemConfigId, 1, hour, timeLeft, 0, 1f, null, 0, null, null, 0, 0, false, false, false, false, 0, 0, false);
        }

        private (int Hour, int TimeLeft) Freshness(int itemConfigId)
        {
            var life = _game.Config._Config_Item_Dict != null && _game.Config._Config_Item_Dict.TryGetValue(itemConfigId, out var item) && item != null ? item.Life : 0;

            return (_game.World._GameTimeManager?.GetHour() ?? 0, life <= 0 ? -1 : HoursPerDay * life);
        }
    }
}
