using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Common;
using Wpf.Ui.Controls;
using Wpf.Ui.Controls.Navigation;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

/// <summary>
/// LLT's plugin navigation API offers only a few icons (<c>ExtensionIcon</c>), none of them a
/// microphone, and an item without an icon shows as a blank button when selected. This sets the
/// icon on the menu item after LLT creates it. Best effort: works with any LLT build, and does
/// nothing if the navigation layout changes.
/// </summary>
internal static class NavigationIconPatcher
{
    private static readonly ConditionalWeakTable<NavigationBase, object> Hooked = new();
    private static readonly HashSet<(string PageTag, SymbolRegular Icon)> Targets = [];
    private static bool _registered;

    /// <summary>Call on the UI thread.</summary>
    public static void Register(string pageTag, SymbolRegular icon)
    {
        Targets.Add((pageTag, icon));

        if (!_registered)
        {
            _registered = true;
            // LLT usually starts in the tray, so the main window (and its menu) may appear much later.
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(Window_Loaded));
        }

        if (Application.Current is { } app)
        {
            foreach (Window window in app.Windows)
                Hook(window);
        }
    }

    private static void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window window)
            Hook(window);
    }

    private static void Hook(DependencyObject root)
    {
        foreach (var navigation in FindDescendants<NavigationBase>(root))
        {
            if (Hooked.TryGetValue(navigation, out _))
                continue;

            Hooked.Add(navigation, new object());
            // LLT adds plugin items after an await in MainWindow_Loaded, so watch for them.
            navigation.Items.CollectionChanged += (_, args) =>
            {
                if (args.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Reset)
                    Patch(navigation);
            };
            Patch(navigation);
        }
    }

    private static void Patch(NavigationBase navigation)
    {
        foreach (var item in navigation.Items.OfType<NavigationItem>())
        {
            foreach (var (pageTag, icon) in Targets)
            {
                if (string.Equals(item.PageTag, pageTag, StringComparison.OrdinalIgnoreCase) && item.Icon == SymbolRegular.Empty)
                    item.Icon = icon;
            }
        }
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current is T match)
            {
                yield return match;
                continue;
            }

            var count = current is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(current) : 0;
            for (var i = 0; i < count; i++)
                queue.Enqueue(VisualTreeHelper.GetChild(current, i));
        }
    }
}
