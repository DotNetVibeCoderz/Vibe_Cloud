using BlazorCloud.Domain;

namespace BlazorCloud.Services;

/// <summary>
/// Global Simulator/Real switch. Simulator is always the default; switching to Real
/// requires the double confirmation implemented in the UI (ModeToggle component).
/// </summary>
public class OperationModeService
{
    private OperationMode _mode;

    public OperationModeService(IConfiguration config)
    {
        _mode = Enum.TryParse<OperationMode>(config["Platform:Mode"], out var m) ? m : OperationMode.Simulator;
    }

    public OperationMode Current => _mode;
    public bool IsSimulator => _mode == OperationMode.Simulator;

    public event Action<OperationMode>? Changed;

    public async Task SwitchAsync(OperationMode mode, SettingsService settings)
    {
        if (_mode == mode) return;
        _mode = mode;
        await settings.SetAsync("Platform:Mode", mode.ToString());
        Changed?.Invoke(mode);
    }
}
