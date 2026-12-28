using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.Chip;
using Koyori.Data;
using Koyori.Ui;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace Koyori.Screens;

/// <summary>
/// タスク一覧の画面の共通部分(My Tasks とプロジェクトの一覧)。
/// 折りたたみ式のアプリバー、絞り込みのチップ、分割リスト、作成の FAB、下端の光を持つ。
/// </summary>
public abstract class TaskListFragment : Fragment
{
    protected static IKoyoriStore Store => Services.Store;
    protected IAppHost App => (IAppHost)RequireActivity();

    CollapsingToolbarLayout collapsing = null!;
    ChipGroup filters = null!;
    TextView empty = null!;
    GlowLightView glow = null!;
    TaskListAdapter adapter = null!;
    int loadVersion;

    /// 読み終えたタスク。読み込み中は null
    protected IReadOnlyList<TaskEntry>? Loaded { get; private set; }

    protected abstract bool ShowStatusName { get; }
    /// 作成を開いたときに選んでおくプロジェクト
    protected virtual Guid? CreateInProject => null;
    protected abstract Task<IReadOnlyList<TaskEntry>> LoadAsync();
    /// 絞り込みを当てた行の並び
    protected abstract IReadOnlyList<ListRow> BuildRows(IReadOnlyList<TaskEntry> tasks);
    protected abstract int EmptyMessage { get; }
    protected abstract void OnScreenCreated();

    public override View OnCreateView(LayoutInflater inflater, ViewGroup? container, Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.screen_task_list, container, false)!;

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);
        var context = RequireContext();
        Loaded = null;

        collapsing = view.FindViewById<CollapsingToolbarLayout>(Resource.Id.collapsing)!;
        filters = view.FindViewById<ChipGroup>(Resource.Id.filters)!;
        empty = view.FindViewById<TextView>(Resource.Id.empty_message)!;
        view.FindViewById<MaterialToolbar>(Resource.Id.toolbar)!.NavigationClick += (_, _) => App.OpenDrawer();

        adapter = new TaskListAdapter(ShowStatusName, entry => App.OpenTask(entry.Task.Id));
        var list = view.FindViewById<RecyclerView>(Resource.Id.task_list)!;
        list.SetLayoutManager(new LinearLayoutManager(context));
        list.SetAdapter(adapter);

        var fab = view.FindViewById<View>(Resource.Id.create_button)!;
        fab.Click += (_, _) => App.ShowCreateTask(CreateInProject);

        // 下端の光。中身の後ろに敷き、開いた瞬間に 1 度光らせる
        glow = new GlowLightView(context) { Tone = GlowTone.Rainbow, State = GlowState.Loading };
        ((ViewGroup)view).AddView(glow, 0, new ViewGroup.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        glow.Flare();

        // アプリバーはステータスバーの分を自分で取る。一覧と FAB はナビゲーションバーを避ける
        TaskViews.OnSystemBarInsets(view, insets =>
        {
            list.SetPadding(insets.Left + context.Dp(16), 0, insets.Right + context.Dp(16), insets.Bottom + context.Dp(112));
            var margins = (ViewGroup.MarginLayoutParams)fab.LayoutParameters!;
            margins.BottomMargin = insets.Bottom + context.Dp(16);
            margins.MarginEnd = insets.Right + context.Dp(16);
            fab.LayoutParameters = margins;
        });

        OnScreenCreated();
    }

    public override void OnStart()
    {
        base.OnStart();
        Store.Changed += Reload;
        Reload();
    }

    public override void OnStop()
    {
        Store.Changed -= Reload;
        base.OnStop();
    }

    protected void SetTitle(string title) => collapsing.Title = title;

    protected void ClearFilters() => filters.RemoveAllViews();

    /// 絞り込みのチップを 1 つ足す。標準のフィルターチップ(単一選択)
    protected void AddFilter(string text, Drawable? icon, bool selected, Action onSelect)
    {
        var chip = (Chip)LayoutInflater.Inflate(Resource.Layout.chip_filter, filters, false)!;
        chip.Id = View.GenerateViewId();
        chip.Text = text;
        if (icon is not null)
        {
            chip.ChipIcon = icon;
            chip.ChipIconVisible = true;
            // アイコンのあるチップは、選択中のチェックを重ねない(色で示す)
            chip.CheckedIconVisible = false;
        }
        chip.Click += (_, _) => onSelect();
        filters.AddView(chip);
        if (selected) filters.Check(chip.Id);
    }

    async void Reload()
    {
        var version = ++loadVersion;
        try
        {
            var tasks = await LoadAsync();
            // 待っている間に画面が閉じた・次の読み込みが始まったら、古い結果は捨てる
            if (version != loadVersion || View is null) return;
            Loaded = tasks;
            Render();
        }
        catch (Exception)
        {
            if (version != loadVersion || View is null) return;
            empty.SetText(Resource.String.load_failed);
            empty.Visibility = ViewStates.Visible;
            glow.State = GlowState.Idle;
        }
    }

    /// 読み終えたタスクに、いまの絞り込みを当てて描き直す
    protected void Render()
    {
        if (Loaded is null || View is null) return;
        var rows = BuildRows(Loaded);
        var isEmpty = !rows.OfType<TaskRow>().Any();
        adapter.Submit(rows);
        empty.SetText(EmptyMessage);
        empty.Visibility = isEmpty ? ViewStates.Visible : ViewStates.Gone;
        // 空の間は光を出し続け、タスクがあれば動かない薄い色にする
        glow.State = isEmpty ? GlowState.Empty : GlowState.Quiet;
    }
}

/// <summary>画面から、画面の外側(ドロワー・画面の切り替え・作成のシート)を呼ぶための窓口。</summary>
public interface IAppHost
{
    void OpenDrawer();
    void OpenTask(Guid taskId);
    void ShowCreateTask(Guid? projectId);
    void OpenDriveFile(Guid fileId);
}
