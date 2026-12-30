using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Noesis;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;

namespace VlsCellMenu
{
    /// <summary>Puts a "Fire Control" tab into the Unit Status window and shows the panel while it is selected.</summary>
    internal static class Tab
    {
        private const int Kind = 0x564C;   // clear of the game's own tab numbers and of other mods'

        private sealed class Slot { public UnitStatusTabViewModel Tab; public ControlPanel Panel; }
        private sealed class Host { public Border Box; public float RetryAt; public int Tries; }

        private static readonly ConditionalWeakTable<UnitStatusViewModel, Slot> Slots = new ConditionalWeakTable<UnitStatusViewModel, Slot>();
        private static readonly ConditionalWeakTable<UnitStatusView, Host> Hosts = new ConditionalWeakTable<UnitStatusView, Host>();
        private static readonly List<WeakReference<UnitStatusView>> Views = new List<WeakReference<UnitStatusView>>();
        private static readonly FieldInfo UnitField = AccessTools.Field(typeof(UnitStatusViewModel), "_unit");
        private static readonly MethodInfo SelectFirst = AccessTools.Method(typeof(UnitStatusViewModel), "SelectFirstAvailableTab");

        public static void AddTo(UnitStatusViewModel vm)
        {
            if (Slots.TryGetValue(vm, out _)) return;
            var slot = new Slot { Tab = new UnitStatusTabViewModel(vm, (UnitStatusTab)Kind, "Fire Control") };
            Slots.Add(vm, slot);
            vm.Tabs.Insert(Math.Min(1, vm.Tabs.Count), slot.Tab);
            UnitChanged(vm);
        }

        public static void UnitChanged(UnitStatusViewModel vm)
        {
            if (!Slots.TryGetValue(vm, out Slot slot)) return;
            var unit = UnitField.GetValue(vm) as ObjectBase;
            bool any = ControlPanel.Has(unit);
            if (slot.Panel != null && slot.Panel.Unit != unit) { slot.Panel.Close(); slot.Panel = null; }
            slot.Tab.IsAvailable = any;
            if (!any && slot.Tab.IsSelected)
            {
                slot.Tab.IsSelected = false;
                SelectFirst?.Invoke(vm, null);
            }
        }

        public static void ViewCreated(UnitStatusView view)
        {
            Views.RemoveAll(w => !w.TryGetTarget(out _));
            Views.Add(new WeakReference<UnitStatusView>(view));
        }

        public static void Tick()
        {
            foreach (var w in Views)
                if (w.TryGetTarget(out UnitStatusView view) && view.IsVisible && view.DataContext is UnitStatusViewModel vm && Slots.TryGetValue(vm, out Slot slot))
                    Show(view, vm, slot);
        }

        private static void Show(UnitStatusView view, UnitStatusViewModel vm, Slot slot)
        {
            Host host = Hosts.GetOrCreateValue(view);
            if (!slot.Tab.IsSelected || !slot.Tab.IsAvailable)
            {
                if (host.Box != null) host.Box.Visibility = Visibility.Collapsed;
                return;
            }
            if (slot.Panel == null)
            {
                var unit = UnitField.GetValue(vm) as ObjectBase;
                if (!ControlPanel.Has(unit)) return;
                slot.Panel = new ControlPanel(unit);
            }
            if (slot.Panel.Style != Settings.Version) { slot.Panel.Close(); slot.Panel = new ControlPanel(slot.Panel.Unit, slot.Panel); }
            if (host.Box == null)
            {
                float now = UnityEngine.Time.realtimeSinceStartup;
                if (host.Tries >= 20 || now < host.RetryAt) return;
                host.RetryAt = now + 0.5f;
                host.Tries++;
                host.Box = MakeBox(view);
                if (host.Box == null)
                {
                    if (host.Tries == 20) Plugin.Log.LogError("The Unit Status window is laid out differently from what this mod expects; the Fire Control tab stays empty.");
                    return;
                }
            }
            if (host.Box.Child != slot.Panel.Root)
            {
                if (VisualTreeHelper.GetParent(slot.Panel.Root) is Border old) old.Child = null;   // from a window closed earlier
                host.Box.Child = slot.Panel.Root;
            }
            host.Box.Visibility = Visibility.Visible;
            slot.Panel.Tick();
        }

        /// <summary>Each of the game's tabs has its own element in one shared panel, shown by a binding to "...Tab.IsSelected". Ours goes beside them.</summary>
        private static Border MakeBox(DependencyObject view)
        {
            var todo = new Stack<DependencyObject>();
            todo.Push(view);
            while (todo.Count > 0)
            {
                DependencyObject d = todo.Pop();
                if (d is FrameworkElement e && VisualTreeHelper.GetParent(e) is Panel panel && BoundToATab(e))
                {
                    var box = new Border { Margin = e.Margin };
                    Grid.SetRow(box, Grid.GetRow(e));
                    Grid.SetColumn(box, Grid.GetColumn(e));
                    Grid.SetRowSpan(box, Grid.GetRowSpan(e));
                    Grid.SetColumnSpan(box, Grid.GetColumnSpan(e));
                    panel.Children.Add(box);
                    return box;
                }
                for (int i = VisualTreeHelper.GetChildrenCount(d) - 1; i >= 0; i--) todo.Push(VisualTreeHelper.GetChild(d, i));
            }
            return null;
        }

        private static bool BoundToATab(FrameworkElement e)
        {
            Binding b = BindingOperations.GetBinding(e, UIElement.VisibilityProperty);
            string path = b?.Path?.Path;
            return path != null && path.EndsWith("Tab.IsSelected", StringComparison.Ordinal);
        }
    }
}
