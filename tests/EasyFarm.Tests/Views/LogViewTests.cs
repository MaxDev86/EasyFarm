using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using EasyFarm.Classes;
using EasyFarm.Views;
using Xunit;

namespace EasyFarm.Tests.Views
{
    public class LogViewTests
    {
        [Fact]
        public void CopiesTheSelectedLinesInTheirOwnOrder()
        {
            RunOnUiThread(() =>
            {
                string copied = null;
                var (view, list) = CreateSut("a", "same", "same", "b");
                view.SetClipboard = x => copied = x;

                list.SelectedItems.Add(list.Items[3]);
                list.SelectedItems.Add(list.Items[1]);
                ApplicationCommands.Copy.Execute(null, list);

                Assert.Equal($"same{Environment.NewLine}b", copied);
            });
        }

        [Fact]
        public void SelectAllAndCopyIncludeLinesWithTheSameText()
        {
            RunOnUiThread(() =>
            {
                string copied = null;
                var (view, list) = CreateSut("a", "same", "same");
                view.SetClipboard = x => copied = x;

                ApplicationCommands.SelectAll.Execute(null, list);
                ApplicationCommands.Copy.Execute(null, list);

                Assert.Equal(string.Join(Environment.NewLine, "a", "same", "same"), copied);
            });
        }

        [Fact]
        public void TheMenuActsOnTheList()
        {
            RunOnUiThread(() =>
            {
                string copied = null;
                var (view, list) = CreateSut("a", "b");
                view.SetClipboard = x => copied = x;
                list.ContextMenu.PlacementTarget = list;
                var items = list.ContextMenu.Items.Cast<MenuItem>().ToList();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                Assert.All(items, x => Assert.Same(list, x.CommandTarget));
                foreach (var item in items.AsEnumerable().Reverse())
                    ((RoutedCommand)item.Command).Execute(null, item.CommandTarget);

                Assert.Equal($"a{Environment.NewLine}b", copied);
            });
        }

        [Fact]
        public void NothingIsCopiedWithoutASelection()
        {
            RunOnUiThread(() =>
            {
                var (_, list) = CreateSut("a");
                Assert.False(ApplicationCommands.Copy.CanExecute(null, list));
            });
        }

        [Fact]
        public void AClipboardInUseDoesNotStopTheProgram()
        {
            RunOnUiThread(() =>
            {
                var isCalled = false;
                var (view, list) = CreateSut("a");
                view.SetClipboard = x =>
                {
                    isCalled = true;
                    throw new COMException("CLIPBRD_E_CANT_OPEN");
                };

                list.SelectAll();
                ApplicationCommands.Copy.Execute(null, list);

                Assert.True(isCalled);
            });
        }

        private static (LogView View, ListBox List) CreateSut(params string[] lines)
        {
            var items = new ObservableCollection<LogLine>(lines.Select(x => new LogLine(x)));
            var view = new LogView { DataContext = new { LoggedItems = items } };
            var list = (ListBox)view.FindName("Lines");
            list.SetBinding(ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding { Source = items });
            return (view, list);
        }

        private static void RunOnUiThread(Action test)
        {
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            error?.Throw();
        }
    }
}
