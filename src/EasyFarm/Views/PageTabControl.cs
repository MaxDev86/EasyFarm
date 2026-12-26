using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EasyFarm.Views
{
    /// <summary>
    ///     A tab control that keeps what was just typed when another tab is opened.
    /// </summary>
    /// <remarks>
    ///     Text fields hand over their text when they lose the focus, but the page is replaced before that. The page
    ///     is already gone when SelectionChanged is raised, so an event handler would come too late.
    /// </remarks>
    public class PageTabControl : TabControl
    {
        public PageTabControl()
        {
            // The theme's style applies to the exact type only.
            SetResourceReference(StyleProperty, typeof(TabControl));
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs e)
        {
            SaveTypedText(this);
            base.OnSelectionChanged(e);
        }

        private static void SaveTypedText(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                var typed = (child as TextBox)?.GetBindingExpression(TextBox.TextProperty);
                if (typed?.IsDirty == true) typed.UpdateSource();

                SaveTypedText(child);
            }
        }
    }
}
