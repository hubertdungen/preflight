#pragma once
#include <algorithm>
#include <cmath>

namespace GainMath {
inline double Clamp(double x, double lo, double hi) { return std::max(lo, std::min(hi, x)); }
// At 100% the caller does not transform anything. Amplification never reduces the original signal.
inline long Scale(long v, double factor) {
    if (factor <= 1) return v;
    double x = std::abs((double)v) / 10000.0;
    double y = x * factor;
    if (y > .7) y = .7 + .3 * (1 - std::exp(-(y - .7) / .3));
    y = Clamp(std::max(x, y), 0, 1);
    return (long)std::lround((v < 0 ? -1 : 1) * y * 10000);
}
inline unsigned long LinearGain(unsigned long value, double factor) {
    return (unsigned long)std::lround(Clamp(value * factor, 0, 10000));
}
inline double Remainder(unsigned long originalGain, unsigned long outputGain, double factor) {
    return originalGain && outputGain ? factor * originalGain / outputGain : 1;
}
}
