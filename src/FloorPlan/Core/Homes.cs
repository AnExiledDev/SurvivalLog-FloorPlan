namespace FloorPlan.Core;

/// <summary>
/// The three characters each have their own home scene, and so their own spots and their own Floor Plan layout. The
/// game names the character by its PlayerSelect id (ConfigManager.GetCurrentPlayerSelectId).
/// </summary>
public sealed record Home(int Id, string Key, string English, string Chinese)
{
    public string Name(bool isChinese) => isChinese ? Chinese : English;

    /// <summary>The layout file's name in the mod's config folder.</summary>
    public string FileName => Key + ".json";
}

public static class Homes
{
    public static readonly Home WageSlave = new(1, "wage-slave", "Wage Slave's home", "打工仔的家");
    public static readonly Home Student = new(2, "student", "Student's home", "大学生的家");
    public static readonly Home WarehouseManager = new(3, "warehouse-manager", "Warehouse Manager's home", "仓库管理员的家");

    public static readonly Home[] All = { WageSlave, Student, WarehouseManager };

    /// <summary>The home of that PlayerSelect id, or null for an id the mod does not know (a character added later).</summary>
    public static Home? Find(int playerSelectId)
    {
        foreach (var home in All)
        {
            if (home.Id == playerSelectId) return home;
        }

        return null;
    }
}
