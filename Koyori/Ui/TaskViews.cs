using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using AndroidX.AppCompat.Content.Res;
using AndroidX.Core.View;
using Google.Android.Material.Color;
using Koyori.Data;

namespace Koyori.Ui;

/// <summary>タスクを描くための小さな部品。標準部品に無いものだけをここで作る。</summary>
public static class TaskViews
{
    public static int Dp(this Context context, float value) =>
        (int)(value * context.Resources!.DisplayMetrics!.Density + 0.5f);

    /// テーマの色を引く。Dynamic Color でもフォールバックの配色でも同じ書き方で済む
    public static Color Themed(this Context context, int attr) => new(MaterialColors.GetColor(context, attr, Color.Gray));

    /// Web の `PRIORITY_CONFIG` と同じ色
    public static Color PriorityColor(Priority priority) => Color.ParseColor(priority switch
    {
        Priority.CriticalFire => "#DC2626",
        Priority.Critical => "#EF4444",
        Priority.High => "#F97316",
        Priority.Medium => "#EAB308",
        Priority.Low => "#6B7280",
        _ => "#9CA3AF",
    });

    public static int PriorityLabel(Priority priority) => priority switch
    {
        Priority.CriticalFire => Resource.String.priority_critical_fire,
        Priority.Critical => Resource.String.priority_critical,
        Priority.High => Resource.String.priority_high,
        Priority.Medium => Resource.String.priority_medium,
        Priority.Low => Resource.String.priority_low,
        _ => Resource.String.priority_trivial,
    };

    /// Web の `formatDeadline` と同じ表記(今日・N日超過・N日後)
    public static string DeadlineText(Context context, int days) => days switch
    {
        0 => context.GetString(Resource.String.deadline_today),
        < 0 => context.GetString(Resource.String.deadline_overdue, -days),
        _ => context.GetString(Resource.String.deadline_in_days, days),
    };

    /// ステータスの色の輪と中の点。完了扱いのステータスは塗りのチェック
    public static Drawable StatusDrawable(Context context, ProjectStatus status, int sizeDp)
    {
        var color = Color.ParseColor(status.Color);
        if (status.IsDoneState)
        {
            var check = AppCompatResources.GetDrawable(context, Resource.Drawable.ic_check_circle)!.Mutate();
            check.SetTint(color);
            return check;
        }

        var ring = new GradientDrawable();
        ring.SetShape(ShapeType.Oval);
        ring.SetStroke(context.Dp(sizeDp / 11f), color);
        var dot = new GradientDrawable();
        dot.SetShape(ShapeType.Oval);
        dot.SetColor(color);
        var layers = new LayerDrawable([ring, dot]);
        var inset = context.Dp(sizeDp * 0.27f);
        layers.SetLayerInset(1, inset, inset, inset, inset);
        layers.SetBounds(0, 0, context.Dp(sizeDp), context.Dp(sizeDp));
        return layers;
    }

    public static Drawable TintedIcon(Context context, int iconRes, Color color)
    {
        var icon = AppCompatResources.GetDrawable(context, iconRes)!.Mutate();
        icon.SetTint(color);
        return icon;
    }

    /// 行の下に並べる小さな情報(キー・優先度・期限など)
    public static TextView MetaText(Context context, string text, Color color, Drawable? icon = null, bool monospace = false)
    {
        var view = new TextView(context) { Text = text };
        view.SetTextSize(ComplexUnitType.Sp, 12);
        view.SetTextColor(color);
        view.SetMaxLines(1);
        if (monospace) view.Typeface = Typeface.Monospace;
        if (icon is not null)
        {
            view.SetCompoundDrawablesRelativeWithIntrinsicBounds(icon, null, null, null);
            view.CompoundDrawablePadding = context.Dp(3);
        }
        view.LayoutParameters = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { MarginEnd = context.Dp(10) };
        return view;
    }

    /// タスク 1 行(item_task.xml)に中身を入れる。一覧・サブタスクで共通
    public static void BindTaskRow(View row, TaskEntry entry, bool showStatusName)
    {
        var context = row.Context!;
        var muted = context.Themed(Resource.Attribute.colorOnSurfaceVariant);
        var isDone = entry.Status.IsDoneState;

        var icon = row.FindViewById<ImageView>(Resource.Id.task_status_icon)!;
        icon.SetImageDrawable(StatusDrawable(context, entry.Status, 22));
        icon.ContentDescription = entry.Status.Name;

        var title = row.FindViewById<TextView>(Resource.Id.task_title)!;
        title.Text = entry.Task.Title;
        title.PaintFlags = isDone ? title.PaintFlags | PaintFlags.StrikeThruText : title.PaintFlags & ~PaintFlags.StrikeThruText;
        title.SetTextColor(isDone ? muted : context.Themed(Resource.Attribute.colorOnSurface));

        var meta = row.FindViewById<LinearLayout>(Resource.Id.task_meta)!;
        meta.RemoveAllViews();
        meta.AddView(MetaText(context, entry.Ref, muted, monospace: true));
        if (showStatusName) meta.AddView(MetaText(context, entry.Status.Name, muted));
        meta.AddView(MetaText(
            context, context.GetString(PriorityLabel(entry.Task.Priority)), muted,
            TintedIcon(context, Resource.Drawable.ic_bars, PriorityColor(entry.Task.Priority))));
        if (entry.DueInDays is { } days)
        {
            var color = entry.IsOverdue ? Color.ParseColor("#DC2626") : muted;
            meta.AddView(MetaText(context, DeadlineText(context, days), color, TintedIcon(context, Resource.Drawable.ic_calendar, color)));
        }
    }

    /// 名前の頭文字の丸。濃い単色は並ぶと騒がしいので、名前の色を薄く敷いて頭文字をその色で書く
    public static TextView Avatar(Context context, string name, int sizeDp)
    {
        string[] seeds = ["#3B82F6", "#10B981", "#F97316", "#A855F7", "#EC4899", "#14B8A6"];
        var color = Color.ParseColor(seeds[(name[0] * 7 + name.Length) % seeds.Length]);
        var disc = new GradientDrawable();
        disc.SetShape(ShapeType.Oval);
        disc.SetColor(Color.Argb(51, color.R, color.G, color.B));

        var view = new TextView(context) { Text = name[..1].ToUpperInvariant(), Gravity = GravityFlags.Center };
        view.SetTextSize(ComplexUnitType.Sp, sizeDp * 0.44f);
        view.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        view.SetTextColor(color);
        view.Background = disc;
        view.ImportantForAccessibility = ImportantForAccessibility.No;
        view.LayoutParameters = new LinearLayout.LayoutParams(context.Dp(sizeDp), context.Dp(sizeDp));
        return view;
    }

    /// システムバーの分の余白を受け取る。受け取ったあとも子(アプリバーなど)へそのまま渡す
    public static void OnSystemBarInsets(View root, Action<AndroidX.Core.Graphics.Insets> apply)
    {
        ViewCompat.SetOnApplyWindowInsetsListener(root, new InsetsListener(apply));
        ViewCompat.RequestApplyInsets(root);
    }

    sealed class InsetsListener(Action<AndroidX.Core.Graphics.Insets> apply) : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat? OnApplyWindowInsets(View? v, WindowInsetsCompat? insets)
        {
            if (insets is null) return insets;
            apply(insets.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout())!);
            return insets;
        }
    }
}

/// View.IOnClickListener を C# の処理で書くための小さな包み
public sealed class ClickListener(Action onClick) : Java.Lang.Object, View.IOnClickListener
{
    public void OnClick(View? v) => onClick();
}
