using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace VoiceAec;

// Implements WASAPI's endpoint callback. WASAPI invokes it on its own worker
// thread for every add/remove/state/default/property change; the panel only
// needs the fact that *something* changed, so all five funnel into one event.
// The default-device callback additionally reports which endpoint took over, so
// the pin guard can react without polling.
internal sealed class DeviceChangeWatcher : IMMNotificationClient
{
    public event Action? Changed;

    /// <summary>默认设备变更(采集或播放)。参数:数据流、角色、新的默认端点 ID。</summary>
    public event Action<DataFlow, Role, string>? DefaultChanged;

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => Fire();

    public void OnDeviceAdded(string deviceId) => Fire();

    public void OnDeviceRemoved(string deviceId) => Fire();

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string? defaultDeviceId)
    {
        // Callbacks run on a WASAPI thread; a handler exception must not escape
        // back through the COM boundary, so swallow it here.
        try { DefaultChanged?.Invoke(flow, role, defaultDeviceId ?? ""); }
        catch { }
        Fire();
    }

    public void OnPropertyValueChanged(string deviceId, PropertyKey propertyKey) => Fire();

    /// <summary>把端点 ID 解析成可读名字(仅用于日志),失败时原样返回。</summary>
    public static string Describe(string? deviceId)
    {
        if (string.IsNullOrEmpty(deviceId)) return "(none)";
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var flow in new[] { DataFlow.Capture, DataFlow.Render })
            {
                foreach (var endpoint in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
                {
                    using (endpoint)
                    {
                        if (string.Equals(endpoint.ID, deviceId, StringComparison.OrdinalIgnoreCase))
                            return endpoint.FriendlyName;
                    }
                }
            }
        }
        catch { }
        return deviceId;
    }

    private void Fire()
    {
        try { Changed?.Invoke(); }
        catch { }
    }
}
