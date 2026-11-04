using System;
using System.Linq;
using System.Reflection;

namespace FloorPlan.Adapters;

/// <summary>
/// Package Bank, when it is installed (0.5.2 or newer). It is optional: without it, furniture that no longer fits its
/// spot goes to the yard instead. Its API is found by name the first time it is needed, so this mod builds and loads
/// without it, and every call fails soft.
/// </summary>
internal static class OptionalBank
{
    public const string Guid = "com.dev.survivallog.packagebank";

    private const string ApiType = "PackageBank.Api.PackageBankApi";

    private static Func<int, int, bool>? _deposit;
    private static bool _isLooked;

    public static bool IsInstalled(Action<string> log) => Find(log);

    /// <summary>Package Bank's Deposit: true when the package is in the bank, false without Package Bank or when it failed.</summary>
    public static bool Deposit(int configId, int dye, Action<string> log)
    {
        if (!Find(log) || _deposit == null) return false;

        try
        {
            return _deposit(configId, dye);
        }
        catch (Exception ex)
        {
            log("putting a package into Package Bank failed: " + ex);

            return false;
        }
    }

    private static bool Find(Action<string> log)
    {
        if (_isLooked) return _deposit != null;

        _isLooked = true;

        try
        {
            var api = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == "PackageBank")?.GetType(ApiType);
            var method = api?.GetMethod("Deposit", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(int), typeof(int) }, null);

            if (method == null)
            {
                log("Package Bank 0.5.2 or newer is not installed, so furniture that no longer fits goes to the yard");

                return false;
            }

            _deposit = (Func<int, int, bool>)Delegate.CreateDelegate(typeof(Func<int, int, bool>), method);
            log("found Package Bank: furniture that no longer fits goes into the bank");

            return true;
        }
        catch (Exception ex)
        {
            _deposit = null;
            log("Package Bank is installed but could not be reached: " + ex.Message);

            return false;
        }
    }
}
