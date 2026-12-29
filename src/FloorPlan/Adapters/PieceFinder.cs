using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using FloorPlan.Core;

namespace FloorPlan.Adapters;

/// <summary>
/// Finds the pieces other mods mark for free placing (see <see cref="PieceMarks"/>). Each mod's FloorPlanPieces class
/// is read once, after every plugin has loaded, each mod on its own so one that fails costs only its own pieces. Until
/// then no piece is marked.
/// </summary>
internal static class PieceFinder
{
    public static PieceMarks Marks { get; private set; } = new();

    /// <summary>Reads the marks once every plugin has loaded. Called once from the plugin's Load.</summary>
    public static void Start(Action<string> log)
    {
        try
        {
            IL2CPPChainloader.Instance.Finished += () => Find(log);
        }
        catch (Exception ex)
        {
            log($"could not wait for the other mods to load, so no mod's pieces get free placing: {ex.Message}");
        }
    }

    /// <summary>Reads every loaded mod's marks, replacing what was read before.</summary>
    public static void Find(Action<string> log)
    {
        var marks = new PieceMarks();

        foreach (var (mod, assembly) in Mods(log))
        {
            try
            {
                if (assembly.GetTypes().FirstOrDefault(IsMarkClass) is not { } type) continue;

                var pieces = type.GetMethod(PieceMarks.MethodName, BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);

                if (pieces == null || !typeof(IEnumerable<KeyValuePair<int, string>>).IsAssignableFrom(pieces.ReturnType))
                {
                    log($"{mod}: {type.FullName} has no public static {PieceMarks.MethodName}() that lists furniture ids and surfaces, so it is skipped");

                    continue;
                }

                var added = marks.Read(mod, () => (IEnumerable<KeyValuePair<int, string>>?)pieces.Invoke(null, null), log);

                log($"{mod}: {added} piece(s) marked for free placing");
            }
            catch (Exception ex)
            {
                log($"{mod}: could not look for its pieces, so none of them get free placing ({ex.GetType().Name}: {ex.Message})");
            }
        }

        Marks = marks;
    }

    private static bool IsMarkClass(Type type) => type.Name == PieceMarks.ClassName && type.IsAbstract && type.IsSealed;

    /// <summary>Each loaded plugin's name and its assembly, one plugin per assembly.</summary>
    private static List<(string Mod, Assembly Assembly)> Mods(Action<string> log)
    {
        var mods = new List<(string, Assembly)>();
        var seen = new HashSet<Assembly>();

        foreach (var plugin in IL2CPPChainloader.Instance.Plugins.Values)
        {
            try
            {
                if (plugin.Instance is not { } instance) continue;

                var assembly = instance.GetType().Assembly;

                if (assembly != typeof(PieceFinder).Assembly && seen.Add(assembly)) mods.Add((plugin.Metadata.Name, assembly));
            }
            catch (Exception ex)
            {
                log($"could not read a loaded plugin: {ex.Message}");
            }
        }

        return mods;
    }
}
