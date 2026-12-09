using CoffeeShopPOS.Data;
using CoffeeShopPOS.Models;
using CoffeeShopPOS.Network;

namespace CoffeeShopPOS.Helpers;

/// <summary>
/// Holds the current authenticated cashier session, cached database settings,
/// and the shared asynchronous TCP client for Kitchen Display communication.
/// </summary>
public static class AppSession
{
    private static AppSettings? _settings;

    public static Cashier? CurrentCashier { get; set; }

    /// <summary>Shared TCP client connecting this POS terminal to the Kitchen Display Server.</summary>
    public static PosNetworkClient NetworkClient { get; } = new();

    public static AppSettings Settings
    {
        get
        {
            if (_settings != null) return _settings;
            try
            {
                _settings = new SettingsRepository().GetSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Settings load fallback: {ex.Message}");
                _settings = SettingsRepository.FactoryDefaults();
            }
            return _settings;
        }
        set => _settings = value;
    }

    public static void RefreshSettings()
    {
        try
        {
            _settings = new SettingsRepository().GetSettings();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Settings refresh fallback: {ex.Message}");
            _settings ??= SettingsRepository.FactoryDefaults();
        }
    }
}
