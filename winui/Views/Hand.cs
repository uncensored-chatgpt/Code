using System.Reflection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;

namespace NoFilterGPT.Code.Views;

// The pointing-hand cursor over something you can click.
// WinUI keeps the cursor in a protected property, so it is set from outside the element this way.
static class Hand
{
    static readonly PropertyInfo? Cursor = typeof(UIElement).GetProperty("ProtectedCursor", BindingFlags.Instance | BindingFlags.NonPublic);

    public static T On<T>(T element) where T : UIElement
    {
        try { Cursor?.SetValue(element, InputSystemCursor.Create(InputSystemCursorShape.Hand)); }
        catch (Exception) { }      // only the look of the cursor
        return element;
    }
}
