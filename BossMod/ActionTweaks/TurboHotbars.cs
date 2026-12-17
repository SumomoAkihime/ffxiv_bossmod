using FFXIVClientStructs.FFXIV.Client.System.Input;
using System.Threading;
using System.Threading.Tasks;
using CSInputData = FFXIVClientStructs.FFXIV.Client.System.Input.InputData;

namespace BossMod.ActionTweaks;

public sealed unsafe class TurboHotbars(ConfigRoot configRoot) : IDisposable
{
    private readonly ActionTweaksConfig _config = configRoot.Get<ActionTweaksConfig>();
    private readonly Dictionary<InputId, long> _nextRepeat = [];
    private bool _inHotbarCheck;

    private delegate void CheckHotbarBindingsDelegate(nint self, byte a2);

#nullable disable
    private HookAddress<CheckHotbarBindingsDelegate> _checkHotbarBindingsHook;
    private HookAddress<CSInputData.Delegates.IsInputIdPressed> _isInputIdPressedHook;
#nullable restore
    private EventSubscription? _configSubscription;

    public void Initialize()
    {
        _configSubscription = _config.Modified.ExecuteAndSubscribe(ApplyEnabled);
    }

    private void ApplyEnabled()
    {
        try
        {
            if (_config.TurboHotbars)
            {
                _checkHotbarBindingsHook ??= new("89 54 24 10 53 41 55 41 57", CheckHotbarBindingsDetour, false);
                _isInputIdPressedHook ??= new(CSInputData.Addresses.IsInputIdPressed, IsInputIdPressedDetour, false);
            }
        }
        catch (Exception ex)
        {
            _checkHotbarBindingsHook?.Dispose();
            _checkHotbarBindingsHook = null!;
            _isInputIdPressedHook?.Dispose();
            _isInputIdPressedHook = null!;
            _config.TurboHotbars = false;
            Service.Log($"[CustomCombos] Failed to initialize turbo hotbars: {ex}");
            _config.Modified.Fire();
            return;
        }
        if (_checkHotbarBindingsHook != null)
            _checkHotbarBindingsHook.Enabled = _config.TurboHotbars;
        if (_isInputIdPressedHook != null)
            _isInputIdPressedHook.Enabled = _config.TurboHotbars;
        if (!_config.TurboHotbars)
            _nextRepeat.Clear();
        return;
    }


    public void Dispose()
    {
        _configSubscription?.Dispose();
        _checkHotbarBindingsHook?.Dispose();
        _isInputIdPressedHook?.Dispose();
    }

    private void CheckHotbarBindingsDetour(nint self, byte a2)
    {
        _inHotbarCheck = true;
        try
        {
            _checkHotbarBindingsHook.Original(self, a2);
        }
        finally
        {
            _inHotbarCheck = false;
        }
    }

    private bool IsInputIdPressedDetour(CSInputData* self, InputId id)
    {
        var pressed = _isInputIdPressedHook.Original(self, id);
        if (!_inHotbarCheck || !_config.TurboHotbars)
            return pressed;

        var now = Environment.TickCount64;
        if (pressed)
        {
            _nextRepeat[id] = now + _config.TurboHotbarInterval;
            return true;
        }
        if (!self->IsInputIdDown(id))
        {
            _nextRepeat.Remove(id);
            return false;
        }
        if (!_nextRepeat.TryGetValue(id, out var next) || now < next)
            return false;
        _nextRepeat[id] = now + _config.TurboHotbarInterval;
        return true;
    }
}
