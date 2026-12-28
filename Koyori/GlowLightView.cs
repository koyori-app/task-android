using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.OS;
using Android.Views;

namespace Koyori;

public enum GlowState { Idle, Quiet, Loading, Empty, Sheet }

public enum GlowTone { Rainbow, Blue }

/// <summary>
/// 面の下端に出す光。Web 版の GlowLight.vue(koyori-app/task)と同じ形・同じ数値で描く。
/// 大きな楕円の上の縁だけを帯として見せ、粗い点で描いたものをなめらかに拡大してぼかす。
///
/// State が Loading・Empty の間と Flare()(面を開いた瞬間)は動いて見え、Idle では沈んで消える。
/// Quiet は Android 版で足した形: 中身がある面の下端に、動かない薄い色だけを残す。
/// 飾りなので読み上げからは隠す。アニメーションを切る設定では、止まった 1 枚だけを描く。
/// </summary>
public sealed class GlowLightView : View
{
    // [中心 x, 中心 y, 半径 x, 半径 y, 色の強さ, 濃さ, 縁のぼかし幅]。位置と半径は面に対する割合
    static readonly float[] TargetIdle = [0.5f, 2, 3, 1.12f, 0.35f, 0, 0.1f];
    static readonly float[] TargetQuiet = [0.5f, 2, 3, 1.42f, 0.85f, 0.55f, 0.4f];
    static readonly float[] TargetLoading = [0.5f, 2, 3, 1.5f, 0.85f, 0.4f, 0.32f];
    static readonly float[] TargetEmpty = [0.5f, 2, 3, 1.6f, 0.8f, 0.5f, 0.36f];
    static readonly float[] TargetSheet = [0.5f, 2, 3, 1.7f, 0.5f, 0.14f, 0.6f];
    static readonly float[] FlareShape = [0.5f, 2, 3, 1.5f, 0.95f, 0.5f, 0.34f];
    static readonly float[] FlareSheetShape = [0.5f, 2, 3, 1.85f, 0.6f, 0.24f, 0.6f];

    /// 描くときの 1 点の大きさ(dp)
    const float PixelDp = 8;
    /// 光らせたあと、沈み始めるまでそのまま見せる時間(ms)
    const long HoldMs = 500;
    const long FrameMs = 33;
    /// むらの模様を引き伸ばす割合(小さいほど、かたまりが大きくなる)
    const float WaveScaleX = 0.45f;
    const float WaveScaleY = 0.3f;

    /// 帯の横方向に順に混ぜる 6 色(青から紫)。差し替えられるようにしてある
    public int[] Palette { get; set; } = [0x3186FF, 0x5B6DFF, 0x8F7BFF, 0x6F8DFF, 0x53C8FF, 0x3AA0FF];

    /// Rainbow は青から紫へ横に混ぜる。Blue は青 1 色(一覧のように中身が主役の面で使う)
    public GlowTone Tone { get; set; } = GlowTone.Rainbow;

    readonly Paint paint = new(PaintFlags.FilterBitmap);
    readonly RectF bounds = new();
    readonly float[] current = (float[])TargetIdle.Clone();

    GlowState state = GlowState.Idle;
    Bitmap? bitmap;
    int[] pixels = [];
    float[] wave1 = [], wave2 = [], wave3 = [];
    int cols, rows;
    bool animating, pendingFlare;
    /// またたきの強さ。Quiet では 0 へ寄せて、止まった色にする
    float twinkleAmount = 1;
    long holdUntil, startedAt, lastFrame;

    public GlowLightView(Context context) : base(context)
    {
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    public GlowState State
    {
        get => state;
        set
        {
            if (state == value) return;
            state = value;
            Run();
        }
    }

    /// 面を開いた瞬間などに 1 度光らせる。少し見せてから、いまの State の形へ沈む
    public void Flare()
    {
        if (bitmap is null)
        {
            pendingFlare = true;
            return;
        }
        if (IsCalm) return;
        Array.Copy(state == GlowState.Sheet ? FlareSheetShape : FlareShape, current, current.Length);
        twinkleAmount = 1;
        holdUntil = SystemClock.UptimeMillis() + HoldMs;
        startedAt = SystemClock.UptimeMillis();
        Run();
    }

    float[] Target => state switch
    {
        GlowState.Quiet => TargetQuiet,
        GlowState.Loading => TargetLoading,
        GlowState.Empty => TargetEmpty,
        GlowState.Sheet => TargetSheet,
        _ => TargetIdle,
    };

    /// 端末でアニメーションが切られているか(Web の prefers-reduced-motion にあたる)
    static bool IsCalm => OperatingSystem.IsAndroidVersionAtLeast(26) && !ValueAnimator.AreAnimatorsEnabled();

    bool IsDark => (Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        var point = PixelDp * Resources!.DisplayMetrics!.Density;
        cols = Math.Max(1, (int)Math.Round(w / point));
        rows = Math.Max(1, (int)Math.Round(h / point));
        bitmap?.Recycle();
        bitmap = Bitmap.CreateBitmap(cols, rows, Bitmap.Config.Argb8888!);
        pixels = new int[cols * rows];
        bounds.Set(0, 0, w, h);

        // またたきの「むら」の位置は変わらないので、点ごとに先に計算しておく。
        // むらの大きさは Web の数値のままだと合わない。Web の広い面では 2〜3 個の大きなかたまりに見えるが、
        // スマホの狭い幅に同じ周期を入れると、小さなかたまりが並んで鱗のように見える。
        // そこで模様を引き伸ばし、幅に 1〜2 個のかたまりが入る大きさにする。縦は幅を基準に測る
        // (高さの割合で測ると、縦長の画面でむらが縦の筋になる)
        wave1 = new float[pixels.Length];
        wave2 = new float[pixels.Length];
        wave3 = new float[pixels.Length];
        for (int y = 0, o = 0; y < rows; y++)
        {
            var py = (float)y / cols * WaveScaleY;
            for (var x = 0; x < cols; x++, o++)
            {
                var px = (float)x / cols * WaveScaleX;
                wave1[o] = MathF.Sin(px * 19 + py * 7);
                wave2[o] = MathF.Sin(py * 17 - px * 11);
                wave3[o] = MathF.Sin(px * 29 - py * 5);
            }
        }

        if (pendingFlare)
        {
            pendingFlare = false;
            Flare();
        }
        Run();
    }

    protected override void OnDetachedFromWindow()
    {
        animating = false;
        base.OnDetachedFromWindow();
    }

    void Run()
    {
        if (bitmap is null) return;
        if (IsCalm)
        {
            // 止まった 1 枚: 目標の形をそのまま描く
            animating = false;
            Array.Copy(Target, current, current.Length);
            twinkleAmount = 0;
            Render(0);
            Invalidate();
            return;
        }
        if (animating) return;
        animating = true;
        PostInvalidateOnAnimation();
    }

    protected override void OnDraw(Canvas canvas)
    {
        if (bitmap is null) return;
        if (animating)
        {
            var now = SystemClock.UptimeMillis();
            if (now - lastFrame >= FrameMs)
            {
                lastFrame = now;
                Step(now);
            }
        }
        canvas.DrawBitmap(bitmap, null, bounds, paint);
        if (animating) PostInvalidateOnAnimation();
    }

    void Step(long now)
    {
        var target = Target;
        if (now > holdUntil)
        {
            for (var i = 0; i < current.Length; i++)
                current[i] += (target[i] - current[i]) * 0.07f;
            twinkleAmount += ((state == GlowState.Quiet ? 0 : 1) - twinkleAmount) * 0.07f;
        }
        // Quiet は落ち着いたら 1 枚描いて止める(動かさないので、描き続けない)
        if (state == GlowState.Quiet && now > holdUntil && twinkleAmount < 0.01f && Settled(target))
        {
            Array.Copy(target, current, current.Length);
            twinkleAmount = 0;
            Render(0);
            animating = false;
            return;
        }
        // 沈みきったら描くのをやめる(Idle の間は何も動かさない)
        if (target[5] == 0 && current[5] < 0.02f)
        {
            Array.Clear(pixels);
            bitmap!.SetPixels(pixels, 0, cols, 0, 0, cols, rows);
            animating = false;
            return;
        }
        Render((now - startedAt) / 1000f);
    }

    bool Settled(float[] target)
    {
        for (var i = 0; i < current.Length; i++)
            if (MathF.Abs(target[i] - current[i]) > 0.004f) return false;
        return true;
    }

    void Render(float t)
    {
        float cx = current[0], cy = current[1], rx = current[2], ry = current[3];
        float colour = Tone == GlowTone.Blue ? 0 : current[4], strength = current[5], soft = current[6];
        // 明るい面では色を白へ寄せる
        var wash = IsDark ? 0f : 0.4f;
        float beat1 = MathF.Sin(t * 1.3f), beat2 = MathF.Sin(t * 0.9f + 2), beat3 = MathF.Sin(t * 1.7f + 4);
        var palette = Palette;
        var count = palette.Length;
        int baseR = (palette[0] >> 16) & 0xFF, baseG = (palette[0] >> 8) & 0xFF, baseB = palette[0] & 0xFF;

        Array.Clear(pixels);
        for (var y = 0; y < rows; y++)
        {
            var py = (float)y / rows;
            var dy = (py - cy) / ry;
            if (dy is > 1.2f or < -1.2f) continue;
            for (int x = 0, o = y * cols; x < cols; x++, o++)
            {
                var px = (float)x / cols;
                var dx = (px - cx) / rx;
                var q = dx * dx + dy * dy;
                if (q > 1.44f) continue;
                var a = (1 - MathF.Sqrt(q)) / soft;
                if (a <= 0) continue;
                if (a > 1) a = 1;
                var twinkle = 1 + 0.15f * twinkleAmount * (wave1[o] * beat1 + wave2[o] * beat2 + wave3[o] * beat3);
                a = MathF.Min(1, a * a * (3 - 2 * a) * twinkle * strength);
                if (a <= 0) continue;

                var u = ((px - cx) * 0.9f + 0.1f) % 1 * count;
                if (u < 0) u += count;
                var i = (int)u;
                var f = u - i;
                var mix = f * f * (3 - 2 * f);
                int from = palette[i % count], to = palette[(i + 1) % count];

                var r = Channel((from >> 16) & 0xFF, (to >> 16) & 0xFF, baseR, mix, colour, wash);
                var g = Channel((from >> 8) & 0xFF, (to >> 8) & 0xFF, baseG, mix, colour, wash);
                var b = Channel(from & 0xFF, to & 0xFF, baseB, mix, colour, wash);
                pixels[o] = ((int)(a * 255) << 24) | (r << 16) | (g << 8) | b;
            }
        }
        bitmap!.SetPixels(pixels, 0, cols, 0, 0, cols, rows);
    }

    static int Channel(int from, int to, int baseValue, float mix, float colour, float wash)
    {
        var c = from + (to - from) * mix;
        c = baseValue + (c - baseValue) * colour;
        return (int)(c + (255 - c) * wash);
    }
}
