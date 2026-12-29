using System;
using ExiledToolkit.Game;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Moves a piece's real model with the mouse while it is dragged, and puts it back exactly where it was when the drag is
/// cancelled or the editor closes. Only the model moves: the piece stays on its spot in the game until it is dropped.
/// </summary>
/// <remarks>
/// The game's layout mode carries a model the same way (AgentModelManager.UpdateBatchCarry eases its transform
/// toward a target each frame) and plays a short landing and a swap bob on it. Those are stopped for the carried model
/// when the drag starts, and a model the game is carrying itself is left alone, so the two never fight over it.
/// </remarks>
internal sealed class PieceCarry
{
    private readonly Action<string> _log;
    private Transform? _model;
    private Vector3 _startPosition;
    private Quaternion _startRotation;
    private bool _hasFailed;

    public PieceCarry(Action<string> log) => _log = log;

    /// <summary>Whether a model is being carried now.</summary>
    public bool IsCarrying => _model != null;

    /// <summary>The model being carried, for measuring it, or null.</summary>
    public GameObject? Model => _model == null ? null : _model.gameObject;

    /// <summary>
    /// Starts carrying the model of the furniture with that logic id, remembering where it stands. False when it has no
    /// model, or the game is carrying it already. A carry already going is put back first.
    /// </summary>
    public bool Begin(long logicInstanceId)
    {
        PutBack();

        try
        {
            var models = Models();

            if (models?.GetAgentModelByLogicInstanceId(logicInstanceId) is not { } model) return false;
            if (model.Obj == null) return false;
            if (models._batchCarryShowId == model.InstanceId) return false;

            StopGameMotion(models, model.InstanceId);

            var transform = model.Obj.transform;

            _model = transform;
            _startPosition = transform.position;
            _startRotation = transform.rotation;

            return true;
        }
        catch (Exception ex)
        {
            Fail("starting to carry a piece", ex);
            Forget();

            return false;
        }
    }

    /// <summary>Puts the carried model at that pose. Call it when the pose changes. A model that is gone ends the carry.</summary>
    public void MoveTo(Pose pose)
    {
        if (!IsAlive()) return;

        try
        {
            _model!.SetPositionAndRotation(
                new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z),
                Quaternion.Euler((float)pose.Rx, (float)pose.Ry, (float)pose.Rz));
        }
        catch (Exception ex)
        {
            Fail("moving a carried piece", ex);
            Forget();
        }
    }

    /// <summary>
    /// Puts the model back where it stood before the drag, exactly, and ends the carry. For a cancelled drag, and when
    /// the editor closes or the home goes away. Nothing happens when nothing is carried.
    /// </summary>
    public void PutBack()
    {
        if (!IsAlive()) return;

        try
        {
            _model!.SetPositionAndRotation(_startPosition, _startRotation);
        }
        catch (Exception ex)
        {
            Fail("putting a carried piece back", ex);
        }

        Forget();
    }

    /// <summary>
    /// Ends the carry and leaves the model where it is, for a drop: the game moves it to its new spot when the spot
    /// changes. Put it back first when the drop was refused.
    /// </summary>
    public void Drop() => Forget();

    /// <summary>Whether the carried model is still there. One that was destroyed ends the carry without a trace.</summary>
    private bool IsAlive()
    {
        if (_model == null)
        {
            Forget();

            return false;
        }

        return true;
    }

    /// <summary>Stops the game's landing and swap bob on that model, so they don't pull it back while it is carried.</summary>
    private static void StopGameMotion(AgentModelManager models, long showId)
    {
        if (models._batchSwapBobShowId == showId) models.StopBatchSwapBob(false);

        models.RemoveBatchLandTween(showId);
    }

    private static AgentModelManager? Models() =>
        GameSingleton.Existing<BattleShowWorld>()?._AgentModelManager;

    private void Forget()
    {
        _model = null;
    }

    private void Fail(string what, Exception ex)
    {
        if (!_hasFailed) _log($"{what} failed, pieces show at their spot until dropped (reported once): {ex}");

        _hasFailed = true;
    }
}
