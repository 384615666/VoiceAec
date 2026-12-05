namespace VoiceAec;

// Shares the existing audio recovery worker; owns no timer or notification subscription.
internal sealed class StartupMicPin(bool enabled, Func<bool> tryPin)
{
    private readonly object gate = new();
    private bool enabled = enabled;
    private bool completed;
    private int polls;
    private const int MaxPolls = 30; // One minute at the recovery worker's 2s interval.

    public bool Enabled { get { lock (gate) return enabled; } }

    public void SetEnabled(bool value)
    {
        lock (gate)
        {
            if (enabled == value) return;
            enabled = value;
            completed = false;
            polls = 0;
        }
    }

    /// <summary>
    /// 系统报告默认输入被别的程序改走时重新武装:不轮询,只让下一次恢复循环
    /// 把默认设备再钉回 CABLE。同时刷新轮询预算,防止随后的通知丢失。
    /// </summary>
    public void Rearm()
    {
        lock (gate)
        {
            if (!enabled) return;
            completed = false;
            polls = 0;
        }
    }

    public void TryPin(bool eventDriven, bool paused)
    {
        lock (gate)
        {
            // Check before doing any COM calls or endpoint enumeration, including
            // when the cable is missing. Notifications can retry after the poll budget.
            if (!enabled || completed || paused || (!eventDriven && polls >= MaxPolls)) return;
            if (!eventDriven) polls++;
            completed = tryPin();
        }
    }
}
