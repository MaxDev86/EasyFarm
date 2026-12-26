using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EasyFarm.Classes;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using EasyFarm.Views;
using Xunit;

namespace EasyFarm.Tests.Views
{
    /// <summary>Text that was just typed, in a field that still has the focus.</summary>
    [Collection("Session")]
    public class TypedTextTests
    {
        [Fact]
        public void TheNameOfThePlayerToFollowIsUsedAsTyped()
        {
            RunWithView(() => new FollowView { DataContext = new FollowViewModel() }, view =>
            {
                FindChildren<TextBox>(view).Single().Text = "Somebody";
                Assert.Equal("Somebody", Config.Instance.FollowedPlayer);
            });
        }

        [Fact]
        public void TheTextFieldsOfAnActionAreKeptWhenAnotherTabIsOpened()
        {
            RunWithView(() => new MainView(), view =>
            {
                var action = new BattleAbility();
                var tabs = (TabControl)view.FindName("MainTabControl");
                view.Resources.Add(new DataTemplateKey(typeof(BattleAbility)),
                    new DataTemplate(typeof(BattleAbility)) { VisualTree = new FrameworkElementFactory(typeof(AbilityView)) });
                tabs.ItemsSource = new object[] { action, new BattleAbility() };
                tabs.SelectedIndex = 0;
                Arrange(view);

                var inner = FindChildren<TabControl>(tabs).Single();
                inner.SelectedItem = inner.Items.OfType<TabItem>().Single(x => Equals(x.Header, "Target"));
                Arrange(view);
                var field = FindChildren<TextBox>(inner)
                    .Single(x => x.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "TargetName");
                FocusManager.SetIsFocusScope(view, true);
                FocusManager.SetFocusedElement(view, field);
                field.Text = "Goblin";
                Assert.NotEqual("Goblin", action.TargetName);

                tabs.SelectedIndex = 1;
                Assert.Equal("Goblin", action.TargetName);
            });
        }

        private static void RunWithView(Func<FrameworkElement> create, Action<FrameworkElement> test)
        {
            ExceptionDispatchInfo error = null;
            var previous = Config.Instance;
            var thread = new Thread(() =>
            {
                try
                {
                    Config.Instance = Config.CreateDefault();
                    var view = create();
                    Arrange(view);
                    test(view);
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Config.Instance = previous;
            error?.Throw();
        }

        private static void Arrange(UIElement element)
        {
            element.Measure(new Size(400, 400));
            element.Arrange(new Rect(0, 0, 400, 400));
            element.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static IEnumerable<T> FindChildren<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found) yield return found;
                foreach (var nested in FindChildren<T>(child)) yield return nested;
            }
        }
    }
}
