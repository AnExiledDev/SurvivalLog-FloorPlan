namespace FloorPlan.Core;

/// <summary>What a key is called on a keyboard, from Unity's name for it.</summary>
public static class KeyLabels
{
    public static string Of(string keyCode) => keyCode switch
    {
        "LeftBracket" => "[",
        "RightBracket" => "]",
        "Backslash" => "\\",
        "PageUp" => "Page Up",
        "PageDown" => "Page Down",
        "LeftArrow" => "Left",
        "RightArrow" => "Right",
        "UpArrow" => "Up",
        "DownArrow" => "Down",
        "None" => "-",
        _ => keyCode,
    };
}
