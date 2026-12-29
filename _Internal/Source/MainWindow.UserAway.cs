namespace WorkChatMini;

public partial class MainWindow
{
    private System.Windows.Threading.DispatcherTimer? _returnWatch;

    // The view on screen was released while nobody was there. Its area takes no mouse input, so the
    // first input anywhere is watched for instead of waiting for the next resource sweep.
    private void StartReturnWatch()
    {
        if (_returnWatch is null)
        {
            _returnWatch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _returnWatch.Tick += (_, _) =>
            {
                if (_isExiting)
                    _returnWatch.Stop();
                else if (UserIdleDetector.TryGetIdleTime(out TimeSpan idle) && idle < TimeSpan.FromSeconds(10))
                    HandleUserReturnFromAway("input");
            };
        }
        _returnWatch.Start();
    }

    private void UpdateUserAwayState()
    {
        if (IsSystemAwakeActivityActive())
        {
            if (_userAwayMode)
                HandleUserReturnFromAway("realtime-media");
            return;
        }

        if (!UserIdleDetector.TryGetIdleTime(out TimeSpan idle))
            return;

        bool away = idle >= UserAwayThreshold;
        if (away == _userAwayMode)
            return;

        _userAwayMode = away;
        if (away)
        {
            AppLogger.Info("RESOURCE", $"User away mode entered | systemIdleMinutes={idle.TotalMinutes:0.0}");
            RecordPerformanceEvent("AWAY", $"enter idleMin={idle.TotalMinutes:0.0}");
        }
        else
        {
            HandleUserReturnFromAway("idle-detector");
        }
    }

    private void MainWindow_UserMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_userAwayMode)
            HandleUserReturnFromAway("mouse");
    }

    private void MainWindow_UserMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_userAwayMode)
            HandleUserReturnFromAway("mouse-button");
    }

    private void MainWindow_UserKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_userAwayMode)
            HandleUserReturnFromAway("keyboard");
    }

    private void HandleUserReturnFromAway(string source)
    {
        bool wasAway = _userAwayMode;
        _userAwayMode = false;
        bool released = _returnWatch?.IsEnabled == true;
        _returnWatch?.Stop();

        // A hidden window restores its view when it is shown.
        if (released && IsWindowPresented)
            _ = RestoreReleasedSurfaceAsync("user-return");

        if (wasAway)
        {
            AppLogger.Info("RESOURCE", $"User away mode exited | source={source}");
            RecordPerformanceEvent("AWAY", $"exit source={source}");
        }
    }
}
