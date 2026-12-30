using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using LenovoLegionToolkit.Lib.Station.Core;
using LenovoLegionToolkit.Lib.Station.Services;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

public sealed class NoiseSuppressionProvider : IExtensionProvider
{
    public const string PluginId = "NoiseSuppression";
    public const string DisplayName = "Noise Suppression";
    private const string DashboardGroupId = "noise-suppression";

    internal static NoiseSuppressionEngine? Engine { get; private set; }

    private IExtensionContext? _context;
    private bool _dashboardRegistered;

    public void Initialize(IExtensionContext context)
    {
        _context = context;

        var engine = new NoiseSuppressionEngine(context, context.GetPluginStoragePath(PluginId));
        Engine = engine;

        context.Navigation.Register(new ExtensionNavigationItem
        {
            Id = "noise-suppression",
            Title = DisplayName,
            PageTag = "noiseSuppression",
            PageType = typeof(NoiseSuppressionPage),
            Icon = ExtensionIcon.None
        });

        _ = context.UiDispatcher.InvokeAsync(() =>
        {
            try
            {
                NavigationIconPatcher.Register("noiseSuppression", Wpf.Ui.Common.SymbolRegular.Mic24);
            }
            catch (Exception ex)
            {
                context.Logger.Error("[NoiseSuppression] Could not set the menu icon", ex);
            }
        });

        _dashboardRegistered = TryRegisterDashboard(context, engine);
        if (!_dashboardRegistered)
            context.Logger.Trace("[NoiseSuppression] This Legion Toolkit build has no dashboard sections for plugins; using the plugin page only.");

        _ = engine.InitializeAsync();
    }

    /// <summary>
    /// Dashboard sections exist only in LLT builds with the plugin dashboard API.
    /// Kept in its own method so older builds fail here (MissingMethodException / TypeLoadException)
    /// rather than when the provider loads.
    /// </summary>
    private static bool TryRegisterDashboard(IExtensionContext context, NoiseSuppressionEngine engine)
    {
        try
        {
            return RegisterDashboard(context, engine);
        }
        catch (MissingMethodException) { return false; }
        catch (MissingMemberException) { return false; }
        catch (TypeLoadException) { return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool RegisterDashboard(IExtensionContext context, NoiseSuppressionEngine engine)
    {
        context.Dashboard.Register(new ExtensionDashboardGroup
        {
            Id = DashboardGroupId,
            Title = DisplayName,
            Order = 100,
            ContentFactory = () => new NoiseSuppressionControl(engine, showDetails: false)
        });
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void UnregisterDashboard(IExtensionContext context) => context.Dashboard.Unregister(DashboardGroupId);

    public Task ExecuteAsync(string action, params object[] args) => Task.CompletedTask;

    public object? GetData(string key) => key switch
    {
        nameof(ExtensionDataKey.Capability) => "NoiseSuppression",
        nameof(ExtensionDataKey.Version) => "1.0.0",
        _ => null
    };

    public void SetData(string key, object? value) { }

    public async ValueTask DisposeAsync()
    {
        if (_dashboardRegistered && _context is not null)
        {
            try { UnregisterDashboard(_context); } catch { /* host shutting down */ }
        }

        if (Engine is { } engine)
        {
            Engine = null;
            await engine.DisposeAsync().ConfigureAwait(false);
        }
    }
}
