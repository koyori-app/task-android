using Android.Content.Res;
using Android.Views;
using AndroidX.AppCompat.App;
using AndroidX.Core.View;
using AndroidX.DrawerLayout.Widget;
using Google.Android.Material.Color;
using Google.Android.Material.Navigation;
using Koyori.Data;
using Koyori.Screens;

namespace Koyori;

/// <summary>
/// アプリの外枠。左のドロワーと、画面(Fragment)を入れる場所を持つ。
/// 画面の切り替え・タスクを開く・作成のシートを出す、はここがまとめて受ける。
/// </summary>
[Activity(
    Label = "@string/app_name",
    MainLauncher = true,
    Theme = "@style/Theme.Koyori",
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class MainActivity : AppCompatActivity, IAppHost
{
    const int ItemMyTasks = 1;
    const int FirstProjectItem = 100;

    DrawerLayout drawer = null!;
    NavigationView nav = null!;
    readonly Dictionary<int, Project> projectItems = [];

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Android 12 以降は壁紙に合わせた色(Material You)。それより前は無彩色のテーマ
        DynamicColors.ApplyToActivityIfAvailable(this);
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);
        ApplyEdgeToEdge();

        drawer = FindViewById<DrawerLayout>(Resource.Id.drawer)!;
        nav = FindViewById<NavigationView>(Resource.Id.nav)!;
        nav.NavigationItemSelected += (_, e) =>
        {
            e.Handled = true;
            drawer.CloseDrawer(GravityCompat.Start);
            if (e.MenuItem.ItemId == ItemMyTasks) ShowMyTasks();
            else if (projectItems.TryGetValue(e.MenuItem.ItemId, out var project)) ShowProject(project);
        };
        // 戻る操作で My Tasks に戻ったら、ドロワーの選択も合わせる
        SupportFragmentManager.BackStackChanged += (_, _) =>
        {
            if (SupportFragmentManager.BackStackEntryCount == 0) nav.SetCheckedItem(ItemMyTasks);
        };
        // 見出しがステータスバーに重ならないよう、その分だけ下げる
        var header = nav.GetHeaderView(0)!;
        var headerTop = header.PaddingTop;
        Ui.TaskViews.OnSystemBarInsets(header, insets =>
            header.SetPadding(header.PaddingLeft, headerTop + insets.Top, header.PaddingRight, header.PaddingBottom));
        BuildDrawer();

        if (savedInstanceState is null)
        {
            SupportFragmentManager.BeginTransaction()
                .SetReorderingAllowed(true)
                .Replace(Resource.Id.content, new MyTasksFragment())
                .Commit();
        }
    }

    void ApplyEdgeToEdge()
    {
        var window = Window!;
        WindowCompat.SetDecorFitsSystemWindows(window, false);
        var night = (Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;
        var controller = WindowCompat.GetInsetsController(window, window.DecorView)!;
        controller.AppearanceLightStatusBars = !night;
        controller.AppearanceLightNavigationBars = !night;
    }

    /// ドロワーの中身: My Tasks のあと、テナントごとにプロジェクトを並べる
    async void BuildDrawer()
    {
        var store = Services.Store;
        nav.GetHeaderView(0)!.FindViewById<TextView>(Resource.Id.drawer_user)!.Text = store.Me.Username;

        var menu = nav.Menu!;
        menu.Clear();
        var myTasks = menu.Add(0, ItemMyTasks, 0, Resource.String.my_tasks)!;
        myTasks.SetIcon(Resource.Drawable.ic_tasks);
        myTasks.SetCheckable(true);
        myTasks.SetChecked(true);

        var tenants = store.GetTenantsAsync();
        var projects = store.GetProjectsAsync();
        await Task.WhenAll(tenants, projects);
        if (IsDestroyed) return;

        projectItems.Clear();
        var nextId = FirstProjectItem;
        foreach (var tenant in tenants.Result)
        {
            var title = tenant.IconEmoji is null ? tenant.Name : $"{tenant.IconEmoji} {tenant.Name}";
            var section = menu.AddSubMenu(title)!;
            foreach (var project in projects.Result.Where(p => p.TenantId == tenant.Id))
            {
                var id = nextId++;
                projectItems[id] = project;
                var item = section.Add(0, id, 0, project.IconEmoji is null ? project.Name : $"{project.IconEmoji} {project.Name}")!;
                // 絵文字の有無で字下げが変わらないよう、アイコンは全部に付ける
                item.SetIcon(Resource.Drawable.ic_folder);
                item.SetCheckable(true);
            }
        }
    }

    /// 土台は常に My Tasks。プロジェクトはその上に 1 枚だけ重ねるので、戻ると My Tasks に戻り、もう一度戻るとアプリを出る
    void ShowMyTasks() => SupportFragmentManager.PopBackStack(null, 1 /* POP_BACK_STACK_INCLUSIVE */);

    void ShowProject(Project project)
    {
        SupportFragmentManager.PopBackStack(null, 1 /* POP_BACK_STACK_INCLUSIVE */);
        SupportFragmentManager.BeginTransaction()
            .SetReorderingAllowed(true)
            .Replace(Resource.Id.content, ProjectTasksFragment.Create(project))
            .AddToBackStack(null)
            .Commit();
    }

    public void OpenDrawer() => drawer.OpenDrawer(GravityCompat.Start);

    public void OpenTask(Guid taskId) =>
        SupportFragmentManager.BeginTransaction()
            .SetReorderingAllowed(true)
            .Replace(Resource.Id.content, TaskDetailFragment.Create(taskId))
            .AddToBackStack(null)
            .Commit();

    public void OpenDriveFile(Guid fileId) =>
        SupportFragmentManager.BeginTransaction()
            .SetReorderingAllowed(true)
            .Replace(Resource.Id.content, DriveFileFragment.Create(fileId))
            .AddToBackStack(null)
            .Commit();

    public void ShowCreateTask(Guid? projectId) =>
        CreateTaskSheet.Create(projectId).Show(SupportFragmentManager, "create_task");
}
