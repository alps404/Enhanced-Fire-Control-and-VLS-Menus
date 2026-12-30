using System;
using MapControl;
using Noesis;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;

namespace VlsCellMenu
{
    /// <summary>The map waits for a target: right-click a track or a position, as in a normal attack order. Middle click or Esc cancels.</summary>
    internal sealed class PickState : InteractionState
    {
        private readonly InteractionStateManager _manager;
        private readonly ObjectBase _shooter;
        private readonly Action<Aim> _picked;
        private bool _done;

        public static PickState Current;

        private PickState(InteractionStateManager manager, ObjectBase shooter, Action<Aim> picked)
        {
            _manager = manager;
            _shooter = shooter;
            _picked = picked;
            CursorName = "attacking";
        }

        public static void Start(ObjectBase shooter, Action<Aim> picked)
        {
            InteractionStateManager m = Globals._mainGameViewModel?.StateManager;
            if (m == null) return;
            Current?.Finish(null);
            (m.CurrentState.Value as InteractionState)?.ClearStates(m);
            Current = new PickState(m, shooter, picked);
            m.PushSingleState(Current);
        }

        public static void Cancel() { Current?.Finish(null); }

        private void Finish(Aim target)
        {
            if (!_done)
            {
                _done = true;
                CursorName = "default";
                if (Current == this) Current = null;
                if (target != null) _picked(target);
            }
            // when another state lies on top, this one leaves as soon as it comes up again
            if (ReferenceEquals(_manager.CurrentState.Value, this)) _manager.PopState<PickState>();
        }

        private bool Valid(ObjectBase o)
        {
            return o != null && _shooter != null && !o.IsDestroyed && o != _shooter;
        }

        public override HitTestResultBehavior MouseAction(object v, RoutedEventArgs args, GeoPosition mousePosition, MapBase map, ref bool handled)
        {
            if (_done) { Finish(null); return HitTestResultBehavior.Stop; }
            ObjectBase under = (v as MapUnitViewModel)?.Unit?.BaseObject;
            if (args is MouseButtonEventArgs click)
            {
                if (click.RightButton == MouseButtonState.Pressed)
                {
                    handled = true;
                    if (Valid(under)) Finish(new Aim(under));
                    else if (!(v is MapUnitViewModel) && !IsOffDisc(map)) Finish(new Aim(mousePosition));
                    return HitTestResultBehavior.Stop;
                }
                if (click.MiddleButton == MouseButtonState.Pressed)
                {
                    handled = true;
                    Finish(null);
                    return HitTestResultBehavior.Stop;
                }
            }
            else CursorName = under == null ? "attacking" : Valid(under) ? "attackunit" : "unavailable";
            return base.MouseAction(v, args, mousePosition, map, ref handled);
        }

        public override bool KeyAction(KeyEventArgs args)
        {
            if (args.Key != Key.Escape) return false;
            Finish(null);
            return true;
        }

        public override void OnExit()
        {
            _done = true;
            if (Current == this) Current = null;
            base.OnExit();
        }
    }
}
