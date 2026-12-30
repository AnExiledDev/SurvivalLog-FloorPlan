using System.Collections.Generic;
using FloorPlan.Core;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>Reads keys that repeat while they are held.</summary>
internal sealed class KeyRepeats
{
    private readonly Dictionary<KeyCode, KeyRepeat> _keys = new();

    /// <summary>How many times a second a held key acts. 0 acts once per press.</summary>
    public double PerSecond { get; set; }

    /// <summary>Whether the key acts this frame. Call it every frame for every key in use, typing or not.</summary>
    public bool Fires(KeyCode key, bool isTyping, bool isRepeating = true)
    {
        if (key == KeyCode.None) return false;
        if (!_keys.TryGetValue(key, out var repeat)) _keys[key] = repeat = new KeyRepeat();

        return repeat.Fires(!isTyping && Input.GetKeyDown(key), !isTyping && Input.GetKey(key), Time.unscaledTimeAsDouble, isRepeating ? PerSecond : 0);
    }
}
