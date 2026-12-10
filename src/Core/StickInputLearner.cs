using System;

namespace Preflight.Core
{
    /// <summary>One deliberate input, relative to a fresh baseline. Does not send input.</summary>
    internal sealed class StickInputLearner
    {
        private readonly bool _buttonsOnly;
        private readonly bool[] _neutral = new bool[6];
        private uint _previous;
        private bool _started, _hatNeutral;
        public StickInputLearner(bool buttonsOnly = false) { _buttonsOnly = buttonsOnly; }
        public string Observe(StickInput input)
        {
            if (input == null) return null;
            if (!_started)
            {
                _previous = input.Buttons; _hatNeutral = input.Pov < 0; _started = true;
                for (int i = 0; i < Math.Min(6, input.Axes.Length); i++) _neutral[i] = Math.Abs(input.Axes[i]) < .25;
                return null;
            }
            uint pressed = input.Buttons & ~_previous; _previous = input.Buttons;
            if (pressed != 0)
            {
                if ((pressed & (pressed - 1)) != 0) return null; // ambiguous chord: release and try one button
                for (int i = 0; i < 32; i++) if ((pressed & (1u << i)) != 0) return "button " + (i + 1);
            }
            if (_buttonsOnly) return null;
            if (input.Pov < 0) _hatNeutral = true;
            else if (_hatNeutral)
            {
                // A diagonal is ambiguous: ask for one direction.
                switch (input.Pov) { case 0: return "pov up"; case 9000: return "pov right"; case 18000: return "pov down"; case 27000: return "pov left"; }
            }
            int best = -1; double strongest = 0, second = 0;
            for (int i = 0; i < Math.Min(6, input.Axes.Length); i++)
            {
                double value = Math.Abs(input.Axes[i]);
                if (double.IsNaN(value) || double.IsInfinity(value)) continue;
                if (value < .25) _neutral[i] = true;
                if (!_neutral[i]) continue;
                if (value > strongest) { second = strongest; strongest = value; best = i; }
                else second = Math.Max(second, value);
            }
            return best >= 0 && strongest >= .65 && strongest - second >= .2
                ? "xyzruv"[best] + (input.Axes[best] >= 0 ? "+" : "-") : null;
        }
    }
}
