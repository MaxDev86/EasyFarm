// ///////////////////////////////////////////////////////////////////
// This file is a part of EasyFarm for Final Fantasy XI
// Copyright (C) 2013-2017 Mykezero
// 
// EasyFarm is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
// 
// EasyFarm is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
// 
// You should have received a copy of the GNU General Public License
// If not, see <http://www.gnu.org/licenses/>.
// ///////////////////////////////////////////////////////////////////
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using EasyFarm.Classes;
using EasyFarm.ViewModels;

namespace EasyFarm.Views
{
    /// <summary>
    ///     Interaction logic for LogView.xaml
    /// </summary>
    public partial class LogView
    {
        public LogView()
        {
            InitializeComponent();
        }

        /// <summary>Puts text on the clipboard.</summary>
        public Action<string> SetClipboard { get; set; } = Clipboard.SetText;

        private void CanCopy(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = Lines.SelectedItems.Count > 0;
        }

        private void SelectAll(object sender, ExecutedRoutedEventArgs e)
        {
            Lines.SelectAll();
        }

        private void Copy(object sender, ExecutedRoutedEventArgs e)
        {
            // Copy in the order of the list; SelectedItems is in the order of selection.
            var selected = Lines.SelectedItems.Cast<LogLine>().ToHashSet();
            var text = string.Join(Environment.NewLine, Lines.Items.Cast<LogLine>().Where(selected.Contains));

            try
            {
                SetClipboard(text);
            }
            catch (ExternalException)
            {
                LogViewModel.Write("Could not copy: another program is using the clipboard");
            }
        }
    }
}