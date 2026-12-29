using System;
using System.Collections.Generic;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The Unity object that hands frames to the session. Each distinct failure is logged once, never rethrown into the
/// game; a failure that repeats every frame would otherwise flood the log.
/// </summary>
public sealed class Ticker : MonoBehaviour
{
    private const int MaxReportedFailures = 20;

    internal static EditorSession? Session;
    internal static PlacingSession? Placing;
    internal static FurnitureFixer? Fixer;
    internal static FloorDumper? Dumper;
    internal static Action<string> Log = _ => { };
    private static readonly HashSet<string> ReportedFailures = new();

    public Ticker(IntPtr pointer) : base(pointer)
    {
    }

    private void Update()
    {
        try
        {
            Session?.Update();
        }
        catch (Exception ex)
        {
            ReportFailure(ex);
        }

        try
        {
            Placing?.Update();
        }
        catch (Exception ex)
        {
            ReportFailure(ex);
        }

        try
        {
            // Cheap when nothing waits: it only acts after an action ended on a piece it could not move.
            Fixer?.RetryIfDue();
        }
        catch (Exception ex)
        {
            ReportFailure(ex);
        }

        try
        {
            Dumper?.Update();
        }
        catch (Exception ex)
        {
            ReportFailure(ex);
        }
    }

    /// <summary>Writes the layout saves that still wait, so quitting right after an edit keeps it.</summary>
    private void OnApplicationQuit()
    {
        try
        {
            Session?.Flush();
        }
        catch (Exception ex)
        {
            Log("saving the layouts on quit failed: " + ex);
        }
    }

    private static void ReportFailure(Exception ex)
    {
        if (ReportedFailures.Count >= MaxReportedFailures || !ReportedFailures.Add(ex.GetType().FullName + ": " + ex.Message)) return;

        Log("update failed (each distinct failure reported once): " + ex);

        if (ReportedFailures.Count == MaxReportedFailures) Log($"{MaxReportedFailures} distinct update failures reported; further ones are not logged");
    }
}
