namespace LumaPdf.Services;

public static class WheelMotion
{
    public static double Advance(double current, double target, double seconds)
    {
        double remaining = (target - current) * Math.Exp(-Math.Clamp(seconds, 0, .08) / .052);
        return Math.Abs(remaining) < .45 ? target : target - remaining;
    }

    public static int Neighbor(int index, int count, int direction, long pauseMs, bool enabled)
    {
        if (!enabled || pauseMs < 350 || index < 0 || index >= count || direction is not (-1 or 1)) return -1;
        int next = index + direction;
        return next >= 0 && next < count ? next : -1;
    }
}
