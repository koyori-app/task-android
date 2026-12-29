using Android.Graphics;
using Android.Media;
using Android.OS;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.Button;
using Google.Android.Material.Slider;
using Koyori.Data;
using Koyori.Ui;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace Koyori.Screens;

/// <summary>
/// Drive のファイルを開く。種類ごとに端末の機能で見せる(WebView は使わない):
/// 画像はそのまま、PDF は PdfRenderer、音声と動画は標準の再生。
/// Office は Web 版の組み込み(ibisOffice)を待っているので、いまは開けない旨を出す。
/// </summary>
public sealed class DriveFileFragment : Fragment
{
    const string ArgFileId = "file_id";

    static IKoyoriStore Store => Services.Store;

    PdfPagesAdapter? pdf;
    MediaPlayer? player;
    Handler? ticker;

    public static DriveFileFragment Create(Guid fileId)
    {
        var args = new Bundle();
        args.PutString(ArgFileId, fileId.ToString());
        return new DriveFileFragment { Arguments = args };
    }

    public override View OnCreateView(LayoutInflater inflater, ViewGroup? container, Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.screen_drive_file, container, false)!;

    public override async void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);
        var context = RequireContext();
        var fileId = Guid.Parse(RequireArguments().GetString(ArgFileId)!);
        var toolbar = view.FindViewById<MaterialToolbar>(Resource.Id.toolbar)!;
        toolbar.NavigationClick += (_, _) => RequireActivity().OnBackPressedDispatcher.OnBackPressed();

        var content = view.FindViewById<FrameLayout>(Resource.Id.file_content)!;
        TaskViews.OnSystemBarInsets(view, insets => content.SetPadding(insets.Left, 0, insets.Right, insets.Bottom));
        content.LayoutChange += (_, _) => CentreOnScreen(content);

        var file = await Store.GetDriveFileAsync(fileId);
        if (View is null) return;
        if (file is null)
        {
            ShowMessage(Resource.String.file_not_found);
            return;
        }
        toolbar.Title = file.Name;

        var kind = DriveFile.KindOf(file.Name);
        if (kind == DriveFileKind.Office)
        {
            ShowMessage(Resource.String.file_office_pending);
            return;
        }
        if (kind == DriveFileKind.Other)
        {
            ShowMessage(Resource.String.file_unsupported);
            return;
        }

        var path = await Store.DownloadDriveFileAsync(fileId);
        if (View is null) return;
        if (path is null)
        {
            ShowMessage(Resource.String.file_unavailable);
            return;
        }
        View.FindViewById<View>(Resource.Id.file_loading)!.Visibility = ViewStates.Gone;

        switch (kind)
        {
            case DriveFileKind.Image: ShowImage(context, content, path, file.Name); break;
            case DriveFileKind.Pdf: ShowPdf(context, content, path); break;
            case DriveFileKind.Audio: ShowAudio(content, path); break;
            case DriveFileKind.Video: ShowVideo(context, content, path); break;
        }
    }

    /// 中央に置く部品(再生の操作、文言、読み込み中)を、上のバーを除いた領域ではなく画面の中央に寄せる。
    /// そのままだと上のバーの分だけ下がって見える
    static void CentreOnScreen(FrameLayout content)
    {
        var lift = -(content.Top - content.PaddingBottom) / 2f;
        for (var i = 0; i < content.ChildCount; i++)
        {
            var child = content.GetChildAt(i)!;
            if (child.LayoutParameters is FrameLayout.LayoutParams { Gravity: GravityFlags.Center, Height: not ViewGroup.LayoutParams.MatchParent })
                child.TranslationY = lift;
        }
    }

    void ShowMessage(int text)
    {
        var view = View!;
        view.FindViewById<View>(Resource.Id.file_loading)!.Visibility = ViewStates.Gone;
        var message = view.FindViewById<TextView>(Resource.Id.file_message)!;
        message.SetText(text);
        message.Visibility = ViewStates.Visible;
    }

    static void ShowImage(Android.Content.Context context, FrameLayout content, string path, string name)
    {
        var image = new ImageView(context) { ContentDescription = name };
        image.SetScaleType(ImageView.ScaleType.FitCenter);
        image.SetImageBitmap(DecodeForScreen(path, context.Resources!.DisplayMetrics!.WidthPixels));
        content.AddView(image, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
    }

    /// 画面の幅に対して大きすぎる画像は、読む段階で縮める(メモリを使いすぎないため)
    public static Bitmap? DecodeForScreen(string path, int targetWidthPx)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        var sample = 1;
        while (bounds.OutWidth / (sample * 2) >= targetWidthPx) sample *= 2;
        return BitmapFactory.DecodeFile(path, new BitmapFactory.Options { InSampleSize = sample });
    }

    void ShowPdf(Android.Content.Context context, FrameLayout content, string path)
    {
        var margin = context.Dp(12);
        var list = new RecyclerView(context);
        list.SetLayoutManager(new LinearLayoutManager(context));
        list.SetPadding(margin, context.Dp(6), margin, context.Dp(6));
        list.SetClipToPadding(false);
        pdf = new PdfPagesAdapter(path, context.Resources!.DisplayMetrics!.WidthPixels - margin * 2);
        list.SetAdapter(pdf);
        content.AddView(list, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
    }

    void ShowAudio(FrameLayout content, string path)
    {
        var panel = LayoutInflater.Inflate(Resource.Layout.view_audio_player, content, false)!;
        content.AddView(panel);
        var toggle = panel.FindViewById<MaterialButton>(Resource.Id.audio_toggle)!;
        var slider = panel.FindViewById<Slider>(Resource.Id.audio_position)!;
        var time = panel.FindViewById<TextView>(Resource.Id.audio_time)!;

        var media = new MediaPlayer();
        player = media;
        media.SetDataSource(path);
        media.Prepare();
        var duration = Math.Max(1, media.Duration);
        slider.ValueFrom = 0;
        slider.ValueTo = duration;

        void Refresh()
        {
            var position = Math.Min(media.CurrentPosition, duration);
            slider.Value = position;
            time.Text = $"{Clock(position)} / {Clock(duration)}";
            toggle.SetIconResource(media.IsPlaying ? Resource.Drawable.ic_pause : Resource.Drawable.ic_play);
            toggle.ContentDescription = GetString(media.IsPlaying ? Resource.String.audio_pause : Resource.String.audio_play);
        }

        // 再生中だけ、位置の表示を進める
        ticker = new Handler(Looper.MainLooper!);
        void Tick()
        {
            if (player != media) return;
            Refresh();
            if (media.IsPlaying) ticker.PostDelayed(Tick, 200);
        }

        toggle.Click += (_, _) =>
        {
            if (media.IsPlaying) media.Pause();
            else media.Start();
            Tick();
        };
        slider.Touch += (_, e) =>
        {
            e.Handled = false;
            if (e.Event?.Action == MotionEventActions.Up) media.SeekTo((int)slider.Value);
        };
        media.Completion += (_, _) =>
        {
            media.SeekTo(0);
            Refresh();
        };
        Refresh();
    }

    static string Clock(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds).ToString(@"m\:ss");

    static void ShowVideo(Android.Content.Context context, FrameLayout content, string path)
    {
        var video = new VideoView(context);
        var controls = new MediaController(context);
        controls.SetAnchorView(video);
        video.SetMediaController(controls);
        video.SetVideoPath(path);
        content.AddView(video, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
        video.SeekTo(1);
    }

    public override void OnStop()
    {
        // 画面を離れたら再生を止める
        if (player is { IsPlaying: true }) player.Pause();
        base.OnStop();
    }

    public override void OnDestroyView()
    {
        ticker?.RemoveCallbacksAndMessages(null);
        ticker = null;
        player?.Release();
        player = null;
        pdf?.Dispose();
        pdf = null;
        base.OnDestroyView();
    }
}
