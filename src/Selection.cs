using System;
using System.Drawing;

namespace SnipTranslate;

internal enum Phase { Ready, Dragging, Corner, Selected, Confirming }

internal sealed class Selection
{
    private Point anchor, pressed;
    internal Phase State { get; private set; }
    internal Rectangle Area { get; private set; }
    internal bool Drawing => State is Phase.Dragging or Phase.Corner;
    internal bool Locked => State is Phase.Selected or Phase.Confirming;
    internal const int Minimum = 5;

    internal void Down(Point p)
    {
        pressed = p;
        if (State == Phase.Selected && Area.Contains(p)) State = Phase.Confirming;
        else
        {
            if (State != Phase.Corner) anchor = p;
            State = Phase.Dragging;
            Move(p);
        }
    }

    internal void Move(Point p)
    {
        if (State == Phase.Confirming && (Math.Abs(pressed.X - p.X) >= Minimum || Math.Abs(pressed.Y - p.Y) >= Minimum))
        {
            State = Phase.Dragging;
            anchor = pressed;
        }
        if (Drawing)
            Area = Rectangle.FromLTRB(Math.Min(anchor.X, p.X), Math.Min(anchor.Y, p.Y),
                Math.Max(anchor.X, p.X), Math.Max(anchor.Y, p.Y));
    }

    internal bool Up(Point p)
    {
        Move(p);
        if (State == Phase.Confirming)
        {
            State = Phase.Selected;
            return Area.Contains(p);
        }
        if (State == Phase.Dragging)
            State = Area.Width >= Minimum && Area.Height >= Minimum ? Phase.Selected : Phase.Corner;
        return false;
    }
}
