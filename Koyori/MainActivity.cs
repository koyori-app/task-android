using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using AndroidX.AppCompat.App;
using AndroidX.AppCompat.Content.Res;
using AndroidX.Core.Content;
using AndroidX.Core.View;
using Google.Android.Material.AppBar;
using Google.Android.Material.Chip;
using Google.Android.Material.Color;
using Google.Android.Material.ListItem;

namespace Koyori;

[Activity(
    Label = "@string/app_name",
    MainLauncher = true,
    Theme = "@style/Theme.Koyori",
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class MainActivity : AppCompatActivity
{
    // Placeholder data so the task list can be judged on a device. Replace with API data.
    sealed record SampleStatus(string Name, string Color, bool IsDone);
    sealed record SamplePriority(string Label, string Color);
    sealed record SampleTask(
        string Title, int Seq, int Status, SamplePriority Priority,
        string? Deadline = null, bool Overdue = false, string[]? Assignees = null, (string Name, string Color)[]? Labels = null);

    const string SampleProjectName = "Koyori Task";
    const string SampleProjectKey = "TASK";

    static readonly SampleStatus[] Statuses =
    [
        new("未着手", "#9CA3AF", false),
        new("進行中", "#3B82F6", false),
        new("レビュー", "#A855F7", false),
        new("完了", "#22C55E", true),
    ];

    // Same colours as the Web and iOS clients.
    static readonly SamplePriority Critical = new("緊急", "#EF4444");
    static readonly SamplePriority High = new("高", "#F97316");
    static readonly SamplePriority Medium = new("中", "#EAB308");
    static readonly SamplePriority Low = new("低", "#6B7280");

    static readonly SampleTask[] Tasks =
    [
        new("リリースノートの下書き", 128, 1, High, "今日", Assignees: ["aoi"]),
        new("API 仕様のレビュー", 131, 2, Medium, "2日後", Assignees: ["ren", "aoi"], Labels: [("backend", "#3B82F6"), ("docs", "#10B981")]),
        new("ログイン画面のエラー表示を直す", 125, 0, Critical, "3日超過", Overdue: true, Assignees: ["mio"], Labels: [("bug", "#EF4444")]),
        new("週次ミーティングの議題をまとめる", 134, 0, Low),
        new("アプリのアイコンを差し替える", 119, 3, Medium, Assignees: ["ren"]),
    ];

    static readonly string[] SeedColors = ["#3B82F6", "#10B981", "#F97316", "#A855F7", "#EC4899", "#14B8A6"];

    float density;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Android 12+: colours follow the wallpaper (Material You). Older versions use the neutral theme.
        DynamicColors.ApplyToActivityIfAvailable(this);
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);
        density = Resources!.DisplayMetrics!.Density;

        ApplyEdgeToEdge();
        FindViewById<CollapsingToolbarLayout>(Resource.Id.collapsing)!.Title = SampleProjectName;
        PopulateFilters();
        PopulateTasks();
    }

    int Dp(float value) => (int)(value * density + 0.5f);

    /// Resolves a theme colour, so Dynamic Color and the fallback palette both work.
    Color Themed(int attr) => new(MaterialColors.GetColor(this, attr, Color.Gray));

    void ApplyEdgeToEdge()
    {
        var window = Window!;
        WindowCompat.SetDecorFitsSystemWindows(window, false);

        var night = (Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;
        var controller = WindowCompat.GetInsetsController(window, window.DecorView)!;
        controller.AppearanceLightStatusBars = !night;
        controller.AppearanceLightNavigationBars = !night;

        // The app bar takes the status bar inset itself; the list and the FAB clear the navigation bar.
        var scroll = FindViewById<View>(Resource.Id.scroll)!;
        var fab = FindViewById<View>(Resource.Id.create_button)!;
        ViewCompat.SetOnApplyWindowInsetsListener(FindViewById<View>(Resource.Id.root)!, new InsetsListener(insets =>
        {
            scroll.SetPadding(insets.Left, 0, insets.Right, insets.Bottom + Dp(112));
            var margins = (ViewGroup.MarginLayoutParams)fab.LayoutParameters!;
            margins.BottomMargin = insets.Bottom + Dp(16);
            margins.MarginEnd = insets.Right + Dp(16);
            fab.LayoutParameters = margins;
        }));
    }

    /// Status filter: standard Material filter chips, single selection.
    void PopulateFilters()
    {
        var group = FindViewById<ChipGroup>(Resource.Id.filters)!;
        var all = FilterChip(group, GetString(Resource.String.filter_all), null);
        foreach (var status in Statuses)
            FilterChip(group, status.Name, StatusDrawable(status, 18));
        group.Check(all.Id);
    }

    Chip FilterChip(ChipGroup group, string text, Drawable? icon)
    {
        var chip = (Chip)LayoutInflater!.Inflate(Resource.Layout.chip_filter, group, false)!;
        chip.Id = View.GenerateViewId();
        chip.Text = text;
        if (icon is not null)
        {
            chip.ChipIcon = icon;
            chip.ChipIconVisible = true;
        }
        group.AddView(chip);
        return chip;
    }
    void PopulateTasks()
    {
        var list = FindViewById<LinearLayout>(Resource.Id.task_list)!;
        foreach (var task in Tasks)
        {
            var status = Statuses[task.Status];
            var row = LayoutInflater!.Inflate(Resource.Layout.item_task, list, false)!;

            row.FindViewById<ImageView>(Resource.Id.task_status_icon)!.SetImageDrawable(StatusDrawable(status, 22));

            var title = row.FindViewById<TextView>(Resource.Id.task_title)!;
            title.Text = task.Title;
            if (status.IsDone)
            {
                title.PaintFlags |= PaintFlags.StrikeThruText;
                title.SetTextColor(Themed(Resource.Attribute.colorOnSurfaceVariant));
            }

            var muted = Themed(Resource.Attribute.colorOnSurfaceVariant);
            var meta = row.FindViewById<LinearLayout>(Resource.Id.task_meta)!;
            meta.AddView(MetaText($"{SampleProjectKey}-{task.Seq}", muted, monospace: true));
            meta.AddView(MetaText(status.Name, muted));
            meta.AddView(MetaText(task.Priority.Label, muted, Resource.Drawable.ic_bars, Color.ParseColor(task.Priority.Color)));
            if (task.Deadline is not null)
            {
                var color = task.Overdue && !status.IsDone ? Color.ParseColor("#DC2626") : muted;
                meta.AddView(MetaText(task.Deadline, color, Resource.Drawable.ic_calendar, color));
            }

            var assignees = row.FindViewById<LinearLayout>(Resource.Id.task_assignees)!;
            foreach (var name in task.Assignees ?? [])
                assignees.AddView(Avatar(name, 20, overlap: assignees.ChildCount > 0));

            if (task.Labels is { Length: > 0 } labels)
            {
                var container = row.FindViewById<LinearLayout>(Resource.Id.task_labels)!;
                container.Visibility = ViewStates.Visible;
                foreach (var (name, color) in labels)
                    container.AddView(LabelText(name, Color.ParseColor(color), muted));
            }

            list.AddView(row);
            // Rounds the outer corners of the first and last rows of the segmented list.
            ((ListItemLayout)row).UpdateAppearance(list.ChildCount - 1, Tasks.Length);
        }
    }

    /// A ring with a filled centre in the status colour; done statuses get a filled check.
    Drawable StatusDrawable(SampleStatus status, int sizeDp)
    {
        var color = Color.ParseColor(status.Color);
        if (status.IsDone)
        {
            var check = AppCompatResources.GetDrawable(this, Resource.Drawable.ic_check_circle)!.Mutate();
            check.SetTint(color);
            return check;
        }

        var ring = new GradientDrawable();
        ring.SetShape(ShapeType.Oval);
        ring.SetStroke(Dp(sizeDp / 11f), color);
        var dot = new GradientDrawable();
        dot.SetShape(ShapeType.Oval);
        dot.SetColor(color);
        var layers = new LayerDrawable([ring, dot]);
        var inset = Dp(sizeDp * 0.27f);
        layers.SetLayerInset(1, inset, inset, inset, inset);
        layers.SetBounds(0, 0, Dp(sizeDp), Dp(sizeDp));
        return layers;
    }

    TextView MetaText(string text, Color color, bool monospace = false) => MetaText(text, color, 0, color, monospace);

    TextView MetaText(string text, Color color, int iconRes, Color iconColor, bool monospace = false)
    {
        var view = new TextView(this) { Text = text };
        view.SetTextSize(ComplexUnitType.Sp, 12);
        view.SetTextColor(color);
        view.SetMaxLines(1);
        if (monospace) view.Typeface = Typeface.Monospace;
        if (iconRes != 0)
        {
            var icon = AppCompatResources.GetDrawable(this, iconRes)!.Mutate();
            icon.SetTint(iconColor);
            view.SetCompoundDrawablesRelativeWithIntrinsicBounds(icon, null, null, null);
            view.CompoundDrawablePadding = Dp(3);
        }
        view.LayoutParameters = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { MarginEnd = Dp(10) };
        return view;
    }

    /// "● name", not a pill, to keep rows light.
    TextView LabelText(string name, Color dotColor, Color textColor)
    {
        var dot = new GradientDrawable();
        dot.SetShape(ShapeType.Oval);
        dot.SetColor(dotColor);
        dot.SetSize(Dp(7), Dp(7));
        var view = MetaText(name, textColor);
        view.SetCompoundDrawablesRelativeWithIntrinsicBounds(dot, null, null, null);
        view.CompoundDrawablePadding = Dp(4);
        return view;
    }

    /// Initial on a pale tint of the person's colour; a solid disc gets noisy when several sit together.
    TextView Avatar(string name, int sizeDp, bool overlap)
    {
        var color = Color.ParseColor(SeedColors[(name[0] * 7 + name.Length) % SeedColors.Length]);
        var disc = new GradientDrawable();
        disc.SetShape(ShapeType.Oval);
        disc.SetColor(Color.Argb(51, color.R, color.G, color.B));
        disc.SetStroke(Dp(1.5f), Themed(Resource.Attribute.colorSurfaceBright));

        var view = new TextView(this) { Text = name[..1].ToUpperInvariant(), Gravity = GravityFlags.Center };
        view.SetTextSize(ComplexUnitType.Sp, sizeDp * 0.44f);
        view.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        view.SetTextColor(color);
        view.Background = new LayerDrawable([new ColorDrawable(Color.Transparent), disc]);
        view.ContentDescription = name;
        view.LayoutParameters = new LinearLayout.LayoutParams(Dp(sizeDp + 3), Dp(sizeDp + 3))
        {
            MarginStart = overlap ? -Dp(sizeDp / 4f) : 0,
        };
        return view;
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