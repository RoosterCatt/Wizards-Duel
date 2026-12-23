using ArcanaDuel.Render;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A board with a drawing on it in the place of words (the bottles of the purple potion).</summary>
public sealed class PictureButton : ActionButton
{
    private readonly CardPicture picture;

    public PictureButton(CardPicture picture) : base("") => this.picture = picture;

    protected override Size MeasureOverride(Size available) => new(picture.Width + Padding.Horizontal + 7 + 4.8, picture.Height + Padding.Vertical + 8 + 4.8);

    public override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var b = RenderBounds;
        picture.Draw(dc, new Rect(b.X + 3 + (b.Width - 7 - picture.Width) / 2, b.Y + 3 + (b.Height - 8 - picture.Height) / 2, picture.Width, picture.Height));
    }
}
