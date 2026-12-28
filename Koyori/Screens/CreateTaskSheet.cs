using Android.Views;
using Google.Android.Material.BottomSheet;
using Google.Android.Material.Button;
using Google.Android.Material.TextField;
using Koyori.Data;

namespace Koyori.Screens;

/// <summary>
/// タスクの作成。プロジェクトを選び、タイトルを入れて作る。作ったタスクは自分が担当になる。
/// ほかの項目(担当者・ラベル・期限など)は、まだ指定できない。
/// </summary>
public sealed class CreateTaskSheet : BottomSheetDialogFragment
{
    const string ArgProjectId = "project_id";

    static IKoyoriStore Store => Services.Store;

    IReadOnlyList<Project> projects = [];
    Project? selected;

    public static CreateTaskSheet Create(Guid? projectId)
    {
        var args = new Bundle();
        if (projectId is { } id) args.PutString(ArgProjectId, id.ToString());
        return new CreateTaskSheet { Arguments = args };
    }

    public override View OnCreateView(LayoutInflater inflater, ViewGroup? container, Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.sheet_create_task, container, false)!;

    public override async void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);
        var projectInput = view.FindViewById<MaterialAutoCompleteTextView>(Resource.Id.project_input)!;
        var titleInput = view.FindViewById<TextInputEditText>(Resource.Id.title_input)!;
        var submit = view.FindViewById<MaterialButton>(Resource.Id.submit_button)!;

        void Validate() => submit.Enabled = selected is not null && !string.IsNullOrWhiteSpace(titleInput.Text);

        titleInput.TextChanged += (_, _) => Validate();
        projectInput.ItemClick += (_, e) =>
        {
            selected = projects[e.Position];
            Validate();
        };
        submit.Click += async (_, _) =>
        {
            if (selected is not { } project) return;
            submit.Enabled = false;
            await Store.CreateTaskAsync(project.Id, titleInput.Text!.Trim());
            if (IsAdded) DismissAllowingStateLoss();
        };

        projects = await Store.GetProjectsAsync();
        if (View is null) return;
        projectInput.SetSimpleItems(projects.Select(p => p.Name).ToArray());

        // 開いたときに選んでおくプロジェクト。指定が無い・見つからないときは先頭
        var wanted = Arguments?.GetString(ArgProjectId);
        selected = projects.FirstOrDefault(p => p.Id.ToString() == wanted) ?? projects.FirstOrDefault();
        if (selected is not null) projectInput.SetText(selected.Name, false);
        Validate();
        titleInput.RequestFocus();
    }
}
