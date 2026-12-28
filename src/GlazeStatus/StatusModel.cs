using System.ComponentModel;
using System.Windows.Threading;
using GlazeStatus.GlazeWM;
using GlazeStatus.Shell;

namespace GlazeStatus;

internal sealed class StatusModel : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Connection _connection = new();
    private readonly CancellationTokenSource _stop = new();
    private Task? _listener;
    private Desktop? _live;
    private Desktop? _preview;
    private bool _listening;

    public Preferences Preferences { get; private set; }
    public Desktop? State => _preview ?? _live;
    public bool IsPreview => _preview != null;
    public bool Starting { get; private set; }
    public event Action? Changed;
    public event Action<string>? Error;

    public StatusModel(Preferences preferences, bool preview = false)
    {
        Preferences = preferences;
        _preview = preview ? Preview.Create() : null;
    }

    public void Listen(bool start = false)
    {
        _listening = true;
        if (IsPreview || _listener != null) return;
        // A requested startup is one-shot. Exiting GlazeWM must not restart it.
        _connection.Changed += state => _dispatcher.InvokeAsync(() =>
        {
            if (start)
            {
                start = false;
                if (state == null) _ = StartAsync();
            }
            if (state == null ? _live == null : _live != null && state.Matches(_live)) return;
            _live = state;
            if (state != null) Starting = false;
            if (!IsPreview) Changed?.Invoke();
        });
        _connection.Warning += message => _dispatcher.InvokeAsync(() => Error?.Invoke(message));
        _listener = Task.Run(() => _connection.RunAsync(_stop.Token));
    }

    public void TogglePreview()
    {
        _preview = IsPreview ? null : Preview.Create();
        if (!IsPreview && _listening) Listen();
        Changed?.Invoke();
    }

    public MonitorState? Screen(TaskbarInfo? bar)
    {
        var state = State;
        if (state == null) return null;
        if (bar == null || IsPreview) return state.Focused;
        return state.OnScreen(bar.Monitor, bar.Info.Screen.Left, bar.Info.Screen.Top) ??
            (bar.Primary && state.Monitors.Length == 1 ? state.Focused : null);
    }

    public void Configure(Preferences preferences)
    {
        Preferences = preferences;
        Changed?.Invoke();
        if (IsPreview) return;
        try { Preferences.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error?.Invoke("无法保存设置，本次运行仍会保留更改。");
        }
    }

    public void Dispatch(MonitorState monitor, Command command)
    {
        if (State is not { } state) return;
        var latest = state.Monitors.FirstOrDefault(m => m.Id == monitor.Id);
        // Buttons from the last render can outlive their window or workspace.
        if (latest == null || latest.Current.Subject != monitor.Current.Subject ||
            latest.Current.Name != monitor.Current.Name) return;
        var request = Commands.Build(state, latest, command);
        if (request == null)
        {
            if (command.Name != null && !Commands.ValidName(command.Name))
                Error?.Invoke("GlazeWM 命令不支持含空格的名称。可用简短的 name，配合 display_name 显示别名。");
            return;
        }
        if (_preview != null)
        {
            _preview = Preview.Apply(_preview, command);
            Changed?.Invoke();
        }
        else if (!_connection.Send(request))
            Error?.Invoke("暂时无法发送操作，请稍后重试。");
    }

    public async Task StartAsync()
    {
        if (Starting || IsPreview || _live != null) return;
        Starting = true;
        Changed?.Invoke();
        try
        {
            Launcher.StartMissing();
            for (int i = 0; i < 25 && _live == null; i++)
                await Task.Delay(400, _stop.Token);
            if (_live == null) Error?.Invoke("尚未连接，请运行 glazewm query monitors 检查安装和配置。");
        }
        catch (Exception ex) when (ex is IOException or Win32Exception or UnauthorizedAccessException)
        {
            Error?.Invoke("无法启动 GlazeWM，请检查安装目录或 PATH。");
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        finally
        {
            Starting = false;
            if (!_stop.IsCancellationRequested) Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener?.Wait(900);
        _stop.Dispose();
    }
}
