using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using Android.Views;
using AndroidX.RecyclerView.Widget;

namespace Koyori.Ui;

/// <summary>
/// PDF のページを縦に並べる。描画は Android 標準の PdfRenderer で、ページを画像にして出す。
///
/// PdfRenderer は同時に 1 ページしか開けないので、描画は 1 つずつ順に行う。
/// 見えているページだけを描き、画面から外れたページの画像は手放す。
/// </summary>
public sealed class PdfPagesAdapter : RecyclerView.Adapter, IDisposable
{
    readonly PdfRenderer renderer;
    readonly ParcelFileDescriptor descriptor;
    readonly int pageWidthPx;
    /// ページごとの縦横比(高さ ÷ 幅)。描く前に枠の高さを決めるのに使う
    readonly float[] ratios;
    readonly object gate = new();
    bool disposed;

    public PdfPagesAdapter(string path, int pageWidthPx)
    {
        this.pageWidthPx = pageWidthPx;
        descriptor = ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly)!;
        renderer = new PdfRenderer(descriptor);
        ratios = new float[renderer.PageCount];
        for (var i = 0; i < ratios.Length; i++)
        {
            using var page = renderer.OpenPage(i)!;
            ratios[i] = (float)page.Height / page.Width;
        }
    }

    public override int ItemCount => ratios.Length;

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var image = new ImageView(parent.Context);
        image.SetBackgroundColor(Color.White);
        var margin = parent.Context!.Dp(6);
        image.LayoutParameters = new RecyclerView.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0)
        {
            TopMargin = margin,
            BottomMargin = margin,
        };
        return new Holder(image);
    }

    public override async void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        var image = (ImageView)holder.ItemView;
        var height = (int)(pageWidthPx * ratios[position]);
        image.LayoutParameters!.Height = height;
        image.SetImageBitmap(null);
        image.ContentDescription = image.Context!.GetString(Resource.String.pdf_page, position + 1, ratios.Length);
        image.Tag = position;

        var bitmap = await Task.Run(() => Render(position, height));
        // 描いている間に、この枠が別のページに使い回されていたら捨てる
        if (bitmap is null || disposed || (int?)image.Tag != position)
        {
            bitmap?.Recycle();
            return;
        }
        image.SetImageBitmap(bitmap);
    }

    public override void OnViewRecycled(Java.Lang.Object holder)
    {
        ((ImageView)((RecyclerView.ViewHolder)holder).ItemView).SetImageBitmap(null);
        base.OnViewRecycled(holder);
    }

    Bitmap? Render(int index, int heightPx)
    {
        lock (gate)
        {
            if (disposed) return null;
            var bitmap = Bitmap.CreateBitmap(pageWidthPx, Math.Max(1, heightPx), Bitmap.Config.Argb8888!);
            // PDF の地は透明なので、先に白で塗る
            bitmap.EraseColor(Color.White);
            using var page = renderer.OpenPage(index)!;
            page.Render(bitmap, null, null, PdfRenderMode.ForDisplay);
            return bitmap;
        }
    }

    public new void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            renderer.Close();
            descriptor.Close();
        }
        base.Dispose();
    }

    sealed class Holder(View view) : RecyclerView.ViewHolder(view);
}
