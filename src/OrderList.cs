using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The orders under way, a row for each, with Hold Fire and Cancel.</summary>
    internal sealed class OrderList
    {
        private sealed class Row { public Order O; public Border Root; public TextBlock Title, State; public Button2 Hold, Remove; }

        public readonly TextBlock Title = Ui.Text("ORDERS", 12, Ui.OnPanel);
        public readonly FrameworkElement Root;
        private readonly StackPanel _queue = new StackPanel();
        private readonly List<Row> _rows = new List<Row>();
        private readonly ObjectBase _unit;
        private readonly Action _refresh;

        public OrderList(ObjectBase unit, Action refresh)
        {
            _unit = unit;
            _refresh = refresh;
            ScrollViewer view = Frame.Scroll(_queue);
            view.MaxHeight = 150;
            Root = Ui.Display("", view, false);
        }

        public void Draw(List<Order> orders)
        {
            if (!orders.SequenceEqual(_rows.Select(r => r.O)))
            {
                _queue.Children.Clear();
                _rows.Clear();
                foreach (Order o in orders) { Row r = MakeRow(o); _rows.Add(r); _queue.Children.Add(r.Root); }
            }
            Title.Text = orders.Count == 0 ? "ORDERS  none" : "ORDERS  " + orders.Count;
            foreach (Row r in _rows)
            {
                Order o = r.O;
                r.Title.Text = "#" + o.No + "  " + Describe.Track(_unit, o.Target) + "   " + string.Join(", ", o.Shots.GroupBy(s => s.Ammo).Select(s => s.Count() + " × " + Describe.Ammo(_unit, s.Key)));
                bool pending = o.Pending.Any();
                int bad = o.FailedCount;
                r.State.Text = pending ? (o.Firing || o.Armed ? "Firing " : "Held ") + o.LaunchedCount + "/" + o.Shots.Count + VlsPanel.Reason(o.Pending)
                    : o.LaunchedCount + " launched" + (bad > 0 ? ", " + bad + " not" + VlsPanel.Reason(o.Shots.Where(s => s.State == ShotState.Failed)) : "");
                r.State.Foreground = pending || bad > 0 ? Ui.Amber : Ui.Green;
                r.Hold.Show(pending);
                r.Hold.Set(o.Firing || o.Armed ? "Hold Fire" : "Fire", true, !(o.Firing || o.Armed));
                r.Remove.Set(pending ? "Cancel" : "Remove", true, false);
            }
        }

        private Row MakeRow(Order o)
        {
            var r = new Row { O = o, Title = Ui.Text("", 13), State = Ui.Text("", 12, Ui.Dim) };
            r.Hold = new Button2("Hold Fire", () => { if (o.Firing || o.Armed) Fire.Hold(o); else Fire.ShootWhenOpen(o); _refresh(); }, Ui.Red);
            r.Remove = new Button2("Cancel", () => { Fire.Remove(o); _refresh(); });
            r.Root = new Border { Background = Ui.Card, Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(8, 3, 4, 3), Child = Ui.Row(r.Title, r.State, r.Hold.Box, r.Remove.Box) };
            return r;
        }
    }
}
