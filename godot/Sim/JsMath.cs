namespace Basketball.Sim;

/// <summary>
/// The transcendental functions as the JavaScript simulation computes them. sim/*.js runs on V8, whose Math.sin,
/// cos, tan, atan, atan2, exp, log and hypot are its own (fdlibm) and not the platform's C library, and the two
/// disagree in the last bit a few times in a hundred. A shot that rattles around the rim magnifies a last bit into
/// a different outcome, so the simulation calls these and never System.Math for them: the same launch then gives
/// the same flight as the JavaScript, and the same flight on every machine.
/// Square roots and the four operations are exact everywhere and need nothing special.
/// </summary>
public static class JsMath
{
    private static double D(ulong bits) => BitConverter.Int64BitsToDouble(unchecked((long)bits));
    private static int Hi(double x) => (int)(BitConverter.DoubleToInt64Bits(x) >> 32);
    private static uint Lo(double x) => unchecked((uint)BitConverter.DoubleToInt64Bits(x));
    private static double WithHi(double x, int hi) => BitConverter.Int64BitsToDouble(((long)hi << 32) | Lo(x));
    private static double ClearLo(double x) => BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(x) & unchecked((long)0xFFFFFFFF00000000UL));

    // ---------- hypot ----------
    // V8 scales by the largest argument and adds the squares with Kahan summation, in argument order.

    public static double Hypot(double a, double b)
    {
        if (double.IsNaN(a) || double.IsNaN(b)) return double.IsInfinity(a) || double.IsInfinity(b) ? double.PositiveInfinity : double.NaN;
        a = Math.Abs(a); b = Math.Abs(b);
        double max = a > b ? a : b;
        if (double.IsPositiveInfinity(max)) return max;
        if (max == 0) return 0;
        double sum = 0, comp = 0;
        Kahan(a / max, ref sum, ref comp);
        Kahan(b / max, ref sum, ref comp);
        return Math.Sqrt(sum) * max;
    }

    public static double Hypot(double a, double b, double c)
    {
        if (double.IsNaN(a) || double.IsNaN(b) || double.IsNaN(c))
            return double.IsInfinity(a) || double.IsInfinity(b) || double.IsInfinity(c) ? double.PositiveInfinity : double.NaN;
        a = Math.Abs(a); b = Math.Abs(b); c = Math.Abs(c);
        double max = a > b ? a : b;
        if (c > max) max = c;
        if (double.IsPositiveInfinity(max)) return max;
        if (max == 0) return 0;
        double sum = 0, comp = 0;
        Kahan(a / max, ref sum, ref comp);
        Kahan(b / max, ref sum, ref comp);
        Kahan(c / max, ref sum, ref comp);
        return Math.Sqrt(sum) * max;
    }

    public static double Hypot(double a, double b, double c, double d)
    {
        if (double.IsNaN(a) || double.IsNaN(b) || double.IsNaN(c) || double.IsNaN(d))
            return double.IsInfinity(a) || double.IsInfinity(b) || double.IsInfinity(c) || double.IsInfinity(d) ? double.PositiveInfinity : double.NaN;
        a = Math.Abs(a); b = Math.Abs(b); c = Math.Abs(c); d = Math.Abs(d);
        double max = a > b ? a : b;
        if (c > max) max = c;
        if (d > max) max = d;
        if (double.IsPositiveInfinity(max)) return max;
        if (max == 0) return 0;
        double sum = 0, comp = 0;
        Kahan(a / max, ref sum, ref comp);
        Kahan(b / max, ref sum, ref comp);
        Kahan(c / max, ref sum, ref comp);
        Kahan(d / max, ref sum, ref comp);
        return Math.Sqrt(sum) * max;
    }

    private static void Kahan(double n, ref double sum, ref double comp)
    {
        double summand = n * n - comp, preliminary = sum + summand;
        comp = (preliminary - sum) - summand;
        sum = preliminary;
    }

    // ---------- sin, cos, tan ----------

    private static readonly double
        InvPio2 = D(0x3FE45F306DC9C883), Pio2_1 = D(0x3FF921FB54400000), Pio2_1t = D(0x3DD0B4611A626331),
        Pio2_2 = D(0x3DD0B4611A600000), Pio2_2t = D(0x3BA3198A2E037073),
        Pio2_3 = D(0x3BA3198A2E000000), Pio2_3t = D(0x397B839A252049C1);

    // the high words of the multiples of pi/2, where the quick reduction would cancel too much
    private static readonly int[] NPio2Hw =
    {
        0x3FF921FB, 0x400921FB, 0x4012D97C, 0x401921FB, 0x401F6A7A, 0x4022D97C, 0x4025FDBB, 0x402921FB,
        0x402C463A, 0x402F6A7A, 0x4031475C, 0x4032D97C, 0x40346B9C, 0x4035FDBB, 0x40378FDB, 0x403921FB,
        0x403AB41B, 0x403C463A, 0x403DD85A, 0x403F6A7A, 0x40407E4C, 0x4041475C, 0x4042106C, 0x4042D97C,
        0x4043A28C, 0x40446B9C, 0x404534AC, 0x4045FDBB, 0x4046C6CB, 0x40478FDB, 0x404858EB, 0x404921FB,
    };

    // The largest |x| the reduction below handles: 2^19 * pi/2. Angles in the simulation are a few radians.
    private const int MediumHi = 0x413921FB;

    // x = n*pi/2 + (y0 + y1), with |y0 + y1| <= pi/4. Returns n.
    private static int RemPio2(double x, out double y0, out double y1)
    {
        int hx = Hi(x), ix = hx & 0x7fffffff;
        if (ix <= 0x3fe921fb) { y0 = x; y1 = 0; return 0; }
        double z, w, t, r, fn;
        if (ix < 0x4002d97c)
        {
            if (hx > 0)
            {
                z = x - Pio2_1;
                if (ix != 0x3ff921fb) { y0 = z - Pio2_1t; y1 = (z - y0) - Pio2_1t; }
                else { z -= Pio2_2; y0 = z - Pio2_2t; y1 = (z - y0) - Pio2_2t; }
                return 1;
            }
            z = x + Pio2_1;
            if (ix != 0x3ff921fb) { y0 = z + Pio2_1t; y1 = (z - y0) + Pio2_1t; }
            else { z += Pio2_2; y0 = z + Pio2_2t; y1 = (z - y0) + Pio2_2t; }
            return -1;
        }
        t = Math.Abs(x);
        int n = (int)(t * InvPio2 + 0.5);
        fn = n;
        r = t - fn * Pio2_1;
        w = fn * Pio2_1t;
        if (n < 32 && ix != NPio2Hw[n - 1]) y0 = r - w;
        else
        {
            int j = ix >> 20;
            y0 = r - w;
            int i = j - ((Hi(y0) >> 20) & 0x7ff);
            if (i > 16)
            {
                t = r; w = fn * Pio2_2; r = t - w;
                w = fn * Pio2_2t - ((t - r) - w);
                y0 = r - w;
                i = j - ((Hi(y0) >> 20) & 0x7ff);
                if (i > 49)
                {
                    t = r; w = fn * Pio2_3; r = t - w;
                    w = fn * Pio2_3t - ((t - r) - w);
                    y0 = r - w;
                }
            }
        }
        y1 = (r - y0) - w;
        if (hx < 0) { y0 = -y0; y1 = -y1; return -n; }
        return n;
    }

    private static readonly double
        S1 = D(0xBFC5555555555549), S2 = D(0x3F8111111110F8A6), S3 = D(0xBF2A01A019C161D5),
        S4 = D(0x3EC71DE357B1FE7D), S5 = D(0xBE5AE5E68A2B9CEB), S6 = D(0x3DE5D93A5ACFD57C);

    private static double KernelSin(double x, double y, bool hasTail)
    {
        int ix = Hi(x) & 0x7fffffff;
        if (ix < 0x3e400000) return x;
        double z = x * x, v = z * x;
        double r = S2 + z * (S3 + z * (S4 + z * (S5 + z * S6)));
        if (!hasTail) return x + v * (S1 + z * r);
        return x - ((z * (0.5 * y - v * r) - y) - v * S1);
    }

    private static readonly double
        C1 = D(0x3FA555555555554C), C2 = D(0xBF56C16C16C15177), C3 = D(0x3EFA01A019CB1590),
        C4 = D(0xBE927E4F809C52AD), C5 = D(0x3E21EE9EBDB4B1C4), C6 = D(0xBDA8FAE9BE8838D4);

    private static double KernelCos(double x, double y)
    {
        int ix = Hi(x) & 0x7fffffff;
        if (ix < 0x3e400000) return 1.0;
        double z = x * x;
        double r = z * (C1 + z * (C2 + z * (C3 + z * (C4 + z * (C5 + z * C6)))));
        if (ix < 0x3FD33333) return 1.0 - (0.5 * z - (z * r - x * y));
        double qx = ix > 0x3fe90000 ? 0.28125 : BitConverter.Int64BitsToDouble((long)(ix - 0x00200000) << 32);
        double hz = 0.5 * z - qx, a = 1.0 - qx;
        return a - (hz - (z * r - x * y));
    }

    private static readonly double[] T =
    {
        D(0x3FD5555555555563), D(0x3FC111111110FE7A), D(0x3FABA1BA1BB341FE), D(0x3F9664F48406D637),
        D(0x3F8226E3E96E8493), D(0x3F6D6D22C9560328), D(0x3F57DBC8FEE08315), D(0x3F4344D8F2F26501),
        D(0x3F3026F71A8D1068), D(0x3F147E88A03792A6), D(0x3F12B80F32F0A7E9), D(0xBEF375CBDB605373),
        D(0x3EFB2A7074BF7AD4),
    };
    private static readonly double Pio4 = D(0x3FE921FB54442D18), Pio4Lo = D(0x3C81A62633145C07);

    // tan(x + y) if iy is 1, -1/tan(x + y) if it is -1
    private static double KernelTan(double x, double y, int iy)
    {
        double z, r, v, w, s;
        int hx = Hi(x), ix = hx & 0x7fffffff;
        if (ix < 0x3e300000)
        {
            if (((ix | (int)Lo(x)) | (iy + 1)) == 0) return 1.0 / Math.Abs(x);
            if (iy == 1) return x;
            double a0, t0;
            z = w = x + y;
            z = ClearLo(z);
            v = y - (z - x);
            t0 = a0 = -1.0 / w;
            t0 = ClearLo(t0);
            s = 1.0 + t0 * z;
            return t0 + a0 * (s + t0 * v);
        }
        if (ix >= 0x3FE59428)
        {
            if (hx < 0) { x = -x; y = -y; }
            z = Pio4 - x;
            w = Pio4Lo - y;
            x = z + w;
            y = 0.0;
        }
        z = x * x;
        w = z * z;
        r = T[1] + w * (T[3] + w * (T[5] + w * (T[7] + w * (T[9] + w * T[11]))));
        v = z * (T[2] + w * (T[4] + w * (T[6] + w * (T[8] + w * (T[10] + w * T[12])))));
        s = z * x;
        r = y + z * (s * (r + v) + y);
        r += T[0] * s;
        w = x + r;
        if (ix >= 0x3FE59428)
        {
            v = iy;
            return (1 - ((hx >> 30) & 2)) * (v - 2.0 * (x - (w * w / (w + v) - r)));
        }
        if (iy == 1) return w;
        double a, t;
        z = ClearLo(w);
        v = r - (z - x);
        t = a = -1.0 / w;
        t = ClearLo(t);
        s = 1.0 + t * z;
        return t + a * (s + t * v);
    }

    public static double Sin(double x)
    {
        int ix = Hi(x) & 0x7fffffff;
        if (ix <= 0x3fe921fb) return KernelSin(x, 0, false);
        if (ix > MediumHi) return Math.Sin(x);
        int n = RemPio2(x, out double y0, out double y1);
        return (n & 3) switch
        {
            0 => KernelSin(y0, y1, true),
            1 => KernelCos(y0, y1),
            2 => -KernelSin(y0, y1, true),
            _ => -KernelCos(y0, y1),
        };
    }

    public static double Cos(double x)
    {
        int ix = Hi(x) & 0x7fffffff;
        if (ix <= 0x3fe921fb) return KernelCos(x, 0);
        if (ix > MediumHi) return Math.Cos(x);
        int n = RemPio2(x, out double y0, out double y1);
        return (n & 3) switch
        {
            0 => KernelCos(y0, y1),
            1 => -KernelSin(y0, y1, true),
            2 => -KernelCos(y0, y1),
            _ => KernelSin(y0, y1, true),
        };
    }

    public static double Tan(double x)
    {
        int ix = Hi(x) & 0x7fffffff;
        if (ix <= 0x3fe921fb) return KernelTan(x, 0, 1);
        if (ix > MediumHi) return Math.Tan(x);
        int n = RemPio2(x, out double y0, out double y1);
        return KernelTan(y0, y1, 1 - ((n & 1) << 1));
    }

    // ---------- atan, atan2 ----------

    private static readonly double[] AtanHi = { D(0x3FDDAC670561BB4F), D(0x3FE921FB54442D18), D(0x3FEF730BD281F69B), D(0x3FF921FB54442D18) };
    private static readonly double[] AtanLo = { D(0x3C7A2B7F222F65E2), D(0x3C81A62633145C07), D(0x3C7007887AF0CBBD), D(0x3C91A62633145C07) };
    private static readonly double[] AT =
    {
        D(0x3FD555555555550D), D(0xBFC999999998EBC4), D(0x3FC24924920083FF), D(0xBFBC71C6FE231671),
        D(0x3FB745CDC54C206E), D(0xBFB3B0F2AF749A6D), D(0x3FB10D66A0D03D51), D(0xBFADDE2D52DEFD9A),
        D(0x3FA97B4B24760DEB), D(0xBFA2B4442C6A6C2F), D(0x3F90AD3AE322DA11),
    };

    public static double Atan(double x)
    {
        int hx = Hi(x), ix = hx & 0x7fffffff, id;
        if (ix >= 0x44100000)
        {
            if (double.IsNaN(x)) return x + x;
            return hx > 0 ? AtanHi[3] + AtanLo[3] : -AtanHi[3] - AtanLo[3];
        }
        if (ix < 0x3fdc0000)
        {
            if (ix < 0x3e200000) return x;
            id = -1;
        }
        else
        {
            x = Math.Abs(x);
            if (ix < 0x3ff30000)
            {
                if (ix < 0x3fe60000) { id = 0; x = (2.0 * x - 1.0) / (2.0 + x); }
                else { id = 1; x = (x - 1.0) / (x + 1.0); }
            }
            else
            {
                if (ix < 0x40038000) { id = 2; x = (x - 1.5) / (1.0 + 1.5 * x); }
                else { id = 3; x = -1.0 / x; }
            }
        }
        double z = x * x, w = z * z;
        double s1 = z * (AT[0] + w * (AT[2] + w * (AT[4] + w * (AT[6] + w * (AT[8] + w * AT[10])))));
        double s2 = w * (AT[1] + w * (AT[3] + w * (AT[5] + w * (AT[7] + w * AT[9]))));
        if (id < 0) return x - x * (s1 + s2);
        z = AtanHi[id] - ((x * (s1 + s2) - AtanLo[id]) - x);
        return hx < 0 ? -z : z;
    }

    private static readonly double PiHi = D(0x400921FB54442D18), PiLo = D(0x3CA1A62633145C07), Pio2Hi = D(0x3FF921FB54442D18);

    public static double Atan2(double y, double x)
    {
        // zeros, infinities and NaN have exact answers, which the platform gives too
        if (!double.IsFinite(x) || !double.IsFinite(y) || x == 0 || y == 0) return Math.Atan2(y, x);
        if (x == 1.0) return Atan(y);
        int hx = Hi(x), hy = Hi(y), ix = hx & 0x7fffffff, iy = hy & 0x7fffffff;
        int m = ((hy >> 31) & 1) | ((hx >> 30) & 2);
        int k = (iy - ix) >> 20;
        double z;
        if (k > 60) z = Pio2Hi + 0.5 * PiLo;
        else if (hx < 0 && k < -60) z = 0.0;
        else z = Atan(Math.Abs(y / x));
        return m switch
        {
            0 => z,
            1 => -z,
            2 => PiHi - (z - PiLo),
            _ => (z - PiLo) - PiHi,
        };
    }

    // ---------- exp, log ----------

    private static readonly double
        Ln2Hi = D(0x3FE62E42FEE00000), Ln2Lo = D(0x3DEA39EF35793C76), InvLn2 = D(0x3FF71547652B82FE),
        P1 = D(0x3FC555555555553E), P2 = D(0xBF66C16C16BEBD93), P3 = D(0x3F11566AAF25DE2C),
        P4 = D(0xBEBBBD41C5D26BF1), P5 = D(0x3E66376972BEA4D0);

    public static double Exp(double x)
    {
        int hi = Hi(x), xsb = (hi >> 31) & 1, hx = hi & 0x7fffffff;
        // past where the answer overflows or all but vanishes: no part of the simulation goes there
        if (hx >= 0x40862E42 || double.IsNaN(x)) return Math.Exp(x);
        double hiPart = 0, lo = 0, c, t, y;
        int k = 0;
        if (hx > 0x3fd62e42)
        {
            if (hx < 0x3FF0A2B2)
            {
                hiPart = xsb == 0 ? x - Ln2Hi : x + Ln2Hi;
                lo = xsb == 0 ? Ln2Lo : -Ln2Lo;
                k = 1 - xsb - xsb;
            }
            else
            {
                k = (int)(InvLn2 * x + (xsb == 0 ? 0.5 : -0.5));
                t = k;
                hiPart = x - t * Ln2Hi;
                lo = t * Ln2Lo;
            }
            x = hiPart - lo;
        }
        else if (hx < 0x3e300000) return 1.0 + x;
        t = x * x;
        c = x - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
        if (k == 0) return 1.0 - ((x * c) / (c - 2.0) - x);
        y = 1.0 - ((lo - (x * c) / (2.0 - c)) - hiPart);
        if (k >= -1021)
        {
            if (k == 1024) return y * 2.0 * D(0x7FE0000000000000);
            return WithHi(y, Hi(y) + (k << 20));
        }
        return WithHi(y, Hi(y) + ((k + 1000) << 20)) * D(0x0170000000000000);
    }

    private static readonly double
        Lg1 = D(0x3FE5555555555593), Lg2 = D(0x3FD999999997FA04), Lg3 = D(0x3FD2492494229359), Lg4 = D(0x3FCC71C51D8E78AF),
        Lg5 = D(0x3FC7466496CB03DE), Lg6 = D(0x3FC39A09D078C69F), Lg7 = D(0x3FC2F112DF3E5244);

    public static double Log(double x)
    {
        int hx = Hi(x);
        // zero, negatives, subnormals, infinity and NaN: exact answers, or nothing the simulation asks for
        if (hx < 0x00100000 || hx >= 0x7ff00000) return Math.Log(x);
        int k = (hx >> 20) - 1023;
        hx &= 0x000fffff;
        int i = (hx + 0x95f64) & 0x100000;
        x = WithHi(x, hx | (i ^ 0x3ff00000));
        k += i >> 20;
        double f = x - 1.0, dk, R;
        if ((0x000fffff & (2 + hx)) < 3)
        {
            if (f == 0)
            {
                if (k == 0) return 0;
                dk = k;
                return dk * Ln2Hi + dk * Ln2Lo;
            }
            R = f * f * (0.5 - 0.33333333333333333 * f);
            if (k == 0) return f - R;
            dk = k;
            return dk * Ln2Hi - ((R - dk * Ln2Lo) - f);
        }
        double s = f / (2.0 + f);
        dk = k;
        double z = s * s;
        i = hx - 0x6147a;
        double w = z * z;
        int j = 0x6b851 - hx;
        double t1 = w * (Lg2 + w * (Lg4 + w * Lg6));
        double t2 = z * (Lg1 + w * (Lg3 + w * (Lg5 + w * Lg7)));
        i |= j;
        R = t2 + t1;
        if (i > 0)
        {
            double hfsq = 0.5 * f * f;
            if (k == 0) return f - (hfsq - s * (hfsq + R));
            return dk * Ln2Hi - ((hfsq - (s * (hfsq + R) + dk * Ln2Lo)) - f);
        }
        if (k == 0) return f - s * (f - R);
        return dk * Ln2Hi - ((s * (f - R) - dk * Ln2Lo) - f);
    }
}
