using System.Drawing.Drawing2D;

namespace EasyClipboard;

// Home preview: fits the picture like PictureBox Zoom, then the mouse wheel zooms in toward the pointer (up to 8x).
// Zoomed all the way out is the fitted preview. Drag to move while zoomed; double-click fits it again.
internal sealed class ZoomPicture : Control
{
    private const double MaxZoom = 8;
    private Image? _image;
    private double _zoom = 1;  // 1 = fitted
    private PointF _center;    // image point shown at the middle of the control
    private Point _dragFrom;

    public ZoomPicture()
    {
        AccessibleName = "Photo preview";
        AccessibleDescription = "Plus and minus zoom, arrows pan, Home fits the photo.";
        TabStop = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    // The owner keeps disposing the image, as it did with PictureBox.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Image? Image
    {
        get => _image;
        set { _image = value; _zoom = 1; _center = value is null ? PointF.Empty : new PointF(value.Width / 2f, value.Height / 2f); Invalidate(); }
    }

    private double Fit => _image is null ? 1 : Math.Min((double)ClientSize.Width / _image.Width, (double)ClientSize.Height / _image.Height);
    private double ViewScale => Fit * _zoom;

    // Keep the picture covering the view when it's larger than it, and centred when it's smaller.
    private void Clamp()
    {
        if (_image is null) return;
        float Axis(float center, int view, int size)
        {
            var half = (float)(view / 2.0 / ViewScale);
            return size * ViewScale <= view ? size / 2f : Math.Clamp(center, half, size - half);
        }
        _center = new PointF(Axis(_center.X, ClientSize.Width, _image.Width), Axis(_center.Y, ClientSize.Height, _image.Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_image is null || ClientSize.Width < 2 || ClientSize.Height < 2) return;
        Clamp();
        var scale = ViewScale;
        var x = ClientSize.Width / 2.0 - _center.X * scale;
        var y = ClientSize.Height / 2.0 - _center.Y * scale;
        e.Graphics.InterpolationMode = _zoom > 2 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic; // crisp pixels when close up
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(_image, (float)x, (float)y, (float)(_image.Width * scale), (float)(_image.Height * scale));
        base.OnPaint(e);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -2, -2));
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_image is null || ViewScale <= 0) return;
        var step = (float)(32 / ViewScale);
        switch (e.KeyCode)
        {
            case Keys.Oemplus: case Keys.Add: _zoom = Math.Min(MaxZoom, _zoom * 1.25); break;
            case Keys.OemMinus: case Keys.Subtract: _zoom = Math.Max(1, _zoom / 1.25); break;
            case Keys.Left: _center.X -= step; break;
            case Keys.Right: _center.X += step; break;
            case Keys.Up: _center.Y -= step; break;
            case Keys.Down: _center.Y += step; break;
            case Keys.Home: case Keys.D0: _zoom = 1; break;
            default: return;
        }
        Cursor = _zoom > 1 ? Cursors.SizeAll : Cursors.Default;
        Clamp();
        Invalidate();
        e.SuppressKeyPress = true;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        if (_image is null) return;
        var zoom = Math.Clamp(_zoom * Math.Pow(1.25, e.Delta / 120.0), 1, MaxZoom);
        if (zoom == _zoom) return;
        // Keep the image point under the pointer where it is.
        var before = ViewScale;
        var offset = new PointF(e.X - ClientSize.Width / 2f, e.Y - ClientSize.Height / 2f);
        var under = new PointF(_center.X + offset.X / (float)before, _center.Y + offset.Y / (float)before);
        _zoom = zoom;
        _center = new PointF(under.X - offset.X / (float)ViewScale, under.Y - offset.Y / (float)ViewScale);
        Cursor = _zoom > 1 ? Cursors.SizeAll : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _dragFrom = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button != MouseButtons.Left || _zoom <= 1) return;
        _center = new PointF(_center.X - (e.X - _dragFrom.X) / (float)ViewScale, _center.Y - (e.Y - _dragFrom.Y) / (float)ViewScale);
        _dragFrom = e.Location;
        Invalidate();
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        base.OnDoubleClick(e);
        Image = _image; // back to fitted
        Cursor = Cursors.Default;
    }
}
