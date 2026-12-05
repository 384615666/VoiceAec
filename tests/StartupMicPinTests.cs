using VoiceAec;

internal static class StartupMicPinTests
{
    public static void Run()
    {
        static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception(name);
            Console.WriteLine("PASS: " + name);
        }

        var calls = 0;
        var ready = false;
        var pin = new StartupMicPin(true, () => { calls++; return ready; });
        pin.TryPin(false, true);
        Check(calls == 0, "paused startup does not inspect or switch default devices");
        for (var i = 0; i < 100; i++) pin.TryPin(false, false);
        Check(calls == 30, "missing cable / failed pin stops periodic enumeration after the startup budget");
        ready = true;
        pin.TryPin(true, false);
        Check(calls == 31, "late cable notification retries even after startup polling stops");
        for (var i = 0; i < 100; i++) pin.TryPin(i % 2 == 0, false);
        Check(calls == 31, "success stops all checks including later default-device notifications");
        pin.SetEnabled(true);
        pin.TryPin(true, false);
        Check(calls == 31, "repeated enabled API requests do not rearm a completed pin");
        pin.SetEnabled(false);
        pin.TryPin(true, false);
        Check(!pin.Enabled && calls == 31, "disabled pin ignores device notifications");
        pin.SetEnabled(true);
        pin.TryPin(false, false);
        Check(pin.Enabled && calls == 32, "off then on resets completion and the exhausted poll budget");

        var concurrentCalls = 0;
        var concurrent = new StartupMicPin(true, () => { Interlocked.Increment(ref concurrentCalls); return true; });
        Parallel.For(0, 100, _ => concurrent.TryPin(true, false));
        Check(concurrentCalls == 1, "concurrent pin requests execute one successful device operation");

        var failures = 0;
        var throwing = new StartupMicPin(true, () => { failures++; throw new InvalidOperationException("COM unavailable"); });
        for (var i = 0; i < 100; i++)
        {
            try { throwing.TryPin(false, false); }
            catch (InvalidOperationException) { }
        }
        Check(failures == 30, "COM exceptions consume the retry budget and never cause endless polling");

        var alreadyDefault = 0;
        var correct = new StartupMicPin(true, () => { alreadyDefault++; return true; });
        correct.TryPin(false, false);
        correct.TryPin(true, false);
        Check(alreadyDefault == 1, "already-correct defaults finish the startup session immediately");

        // 外部程序把默认输入改走:Rearm 允许再钉一次(事件驱动,不是轮询)
        var rearmCalls = 0;
        var rearm = new StartupMicPin(true, () => { rearmCalls++; return true; });
        rearm.TryPin(false, false);
        rearm.TryPin(true, false);
        Check(rearmCalls == 1, "completed pin ignores ordinary notifications");
        rearm.Rearm();
        rearm.TryPin(true, false);
        Check(rearmCalls == 2, "rearm pins again after an external default change");
        rearm.Rearm();
        rearm.SetEnabled(false);
        rearm.Rearm();
        rearm.TryPin(true, false);
        Check(rearmCalls == 2, "rearm respects a disabled pin");

        // Rearm 同时刷新轮询预算,避免事件丢失后永远不再尝试
        var budgetCalls = 0;
        var budget = new StartupMicPin(true, () => { budgetCalls++; return false; });
        for (var i = 0; i < 30; i++) budget.TryPin(false, false);
        Check(budgetCalls == 30, "budget exhausted before rearm");
        budget.Rearm();
        for (var i = 0; i < 30; i++) budget.TryPin(false, false);
        Check(budgetCalls == 60, "rearm refreshes the retry budget");
    }
}
