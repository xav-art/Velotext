// Velotext: main window behaviour (tree selection, keyboard, drag and drop, rename, close to tray).
// Copyright (c) 2026 Velotext contributors. Licensed under the MIT License.

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Velotext.App.ViewModels;

namespace Velotext.App.Views;

/// <summary>The main window. Closing it hides it; Velotext keeps running in the tray.</summary>
public sealed partial class MainWindow : Window
{
    private static readonly Predicate<object> s_isVisible = node => node is TreeNodeViewModel { IsVisible: true };

    /// <summary>Below this height of the right panel, the empty view has no room for the drawing under its text.</summary>
    private const double HorizonMinimumHeight = 400;

    private static readonly DependencyPropertyKey s_showsHorizonKey =
        DependencyProperty.RegisterReadOnly(nameof(ShowsHorizon), typeof(bool), typeof(MainWindow), new PropertyMetadata(true));

    private static readonly DependencyPropertyKey s_showsKeyboardFocusKey =
        DependencyProperty.RegisterReadOnly(nameof(ShowsKeyboardFocus), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    private readonly MainViewModel _viewModel;
    private Point _dragStart;
    private TreeNodeViewModel? _dragCandidate;
    private DropIndicatorAdorner? _dropIndicator;
    private bool _refreshingLists;

    /// <summary>Creates the window.</summary>
    /// <param name="viewModel">The main view model.</param>
    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        viewModel.FocusPhraseNameRequested += OnFocusPhraseName;
        viewModel.FocusNodeRequested += OnFocusNode;
        viewModel.FilterChanged += OnFilterChanged;
        ContentEditor.LinkRequested += (current, problem) => MessageDialog.Prompt(
            this,
            "Link address",
            problem ?? "Type a web address, mailto:name@example.com or tel:+4512345678. To remove the link, clear the field.",
            current,
            "Save link");
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Find, (_, _) => FocusSearch()));
    }

    /// <summary>Raised when the user closes the window; the app decides whether to hide or exit.</summary>
    public event EventHandler<CancelEventArgs>? CloseRequested;

    /// <summary>True when the empty view has room for the planet drawing.</summary>
    public bool ShowsHorizon => (bool)GetValue(s_showsHorizonKey.DependencyProperty);

    /// <summary>True after a key press and false after a mouse click, so list rows show the focus ring only for keyboard use.</summary>
    public bool ShowsKeyboardFocus => (bool)GetValue(s_showsKeyboardFocusKey.DependencyProperty);

    /// <summary>
    /// Puts the window where it was last time. A place that no longer fits the screens (a monitor was
    /// removed) is ignored, and the window opens centred instead.
    /// </summary>
    /// <param name="placement">The saved placement, or <c>null</c>.</param>
    public void ApplyPlacement(Core.Settings.WindowPlacement? placement)
    {
        if (placement is not { IsValid: true } || !IsOnScreen(placement))
        {
            return;
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
        if (placement.Maximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Returns the current place and size; for a maximized window, its normal place and size.</summary>
    public Core.Settings.WindowPlacement CapturePlacement()
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height) : RestoreBounds;
        return new Core.Settings.WindowPlacement
        {
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = WindowState == WindowState.Maximized,
        };
    }

    /// <summary>True when enough of the title bar area lies on the screens to grab the window.</summary>
    internal static bool IsOnScreen(Core.Settings.WindowPlacement placement)
    {
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var titleBar = new Rect(placement.Left, placement.Top, placement.Width, 40);
        var visible = Rect.Intersect(screens, titleBar);
        return !visible.IsEmpty && visible.Width >= 120 && visible.Height >= 20;
    }

    /// <summary>Shows the window and brings it to the front.</summary>
    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowCaption.Apply(this);
    }

    /// <inheritdoc />
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        SetValue(s_showsKeyboardFocusKey, true);
        base.OnPreviewKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        SetValue(s_showsKeyboardFocusKey, false);
        base.OnPreviewMouseDown(e);
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        CloseRequested?.Invoke(this, e);
        base.OnClosing(e);
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        // The window can close while Velotext keeps running (it is released when hidden for a while), so it
        // saves the last typing and lets go of the view model, which is dropped with it.
        ContentEditor.Flush();
        _viewModel.FocusPhraseNameRequested -= OnFocusPhraseName;
        _viewModel.FocusNodeRequested -= OnFocusNode;
        _viewModel.FilterChanged -= OnFilterChanged;
        base.OnClosed(e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FocusSearch();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private static T? FindAncestor<T>(DependencyObject? element)
        where T : DependencyObject
    {
        while (element is not null and not T)
        {
            element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        return element as T;
    }

    private void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnFocusPhraseName(object? sender, PhraseViewModel phrase)
    {
        // Wait until the editor shows the new phrase, then select its name for typing.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        });
    }

    private static T? FindDescendant<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? FindDescendant<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the row of a node. The list builds rows only for what is on screen, so this walks down from the
    /// top level and scrolls each folder on the way into view until its row exists.
    /// </summary>
    private TreeViewItem? RealizeContainer(TreeNodeViewModel node)
    {
        var path = new Stack<TreeNodeViewModel>();
        for (var current = node; current is not null; current = current.Parent)
        {
            path.Push(current);
        }

        ItemsControl owner = Tree;
        foreach (var step in path)
        {
            if (owner is TreeViewItem folder)
            {
                folder.IsExpanded = true;
            }

            owner.UpdateLayout();
            if (owner.ItemContainerGenerator.ContainerFromItem(step) is not TreeViewItem item)
            {
                var index = owner.Items.IndexOf(step);
                if (index < 0 || FindDescendant<VirtualizingStackPanel>(owner) is not { } panel)
                {
                    return null;
                }

                panel.BringIndexIntoViewPublic(index);
                owner.UpdateLayout();
                if (owner.ItemContainerGenerator.ContainerFromItem(step) is not TreeViewItem scrolled)
                {
                    return null;
                }

                item = scrolled;
            }

            owner = item;
        }

        return owner as TreeViewItem;
    }

    private void OnFocusNode(object? sender, TreeNodeViewModel node)
    {
        // Wait until the tree has created the containers, then put keyboard focus on the node.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusNode(node));
    }

    private void FocusNode(TreeNodeViewModel node)
    {
        if (RealizeContainer(node) is { } item)
        {
            item.BringIntoView();
            item.Focus();
        }
        else
        {
            Tree.Focus();
        }
    }

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        // Rebuilding rows moves the list's own selection (for example to the folder of a row that went away).
        // That is not the user's choice, so the open phrase stays. The same goes for "nothing selected" while the
        // selected node has no row yet, for example a new folder.
        var waitsForRow = e.NewValue is null && _viewModel.SelectedNode is { IsSelected: true };
        if (!_refreshingLists && !waitsForRow)
        {
            _viewModel.SelectedNode = e.NewValue as TreeNodeViewModel;
        }
    }

    /// <summary>
    /// Shows the rows that match the search. The lists are filtered, not hidden row by row: a hidden row has no
    /// height, and a list that builds only the rows on screen would then build all of them.
    /// </summary>
    private void OnFilterChanged(object? sender, FilterChangedEventArgs e)
    {
        var hadFocus = Tree.IsKeyboardFocusWithin;
        _refreshingLists = true;
        try
        {
            foreach (var folder in e.Folders)
            {
                RefreshView(folder.Children, e.Filtering);
            }

            if (e.Roots)
            {
                RefreshView(_viewModel.TreeRoots, e.Filtering);
            }

            _viewModel.NormalizeSelection();
        }
        finally
        {
            _refreshingLists = false;
        }

        if (hadFocus && _viewModel.SelectedNode is { IsVisible: true } selected)
        {
            OnFocusNode(this, selected);
        }
    }

    private static void RefreshView(IEnumerable<TreeNodeViewModel> nodes, bool filtering)
    {
        var view = CollectionViewSource.GetDefaultView(nodes);
        var filter = filtering ? s_isVisible : null;
        if (view.Filter != filter)
        {
            view.Filter = filter; // refreshes the view
        }
        else
        {
            view.Refresh();
        }
    }

    private void OnTreeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox)
        {
            return;
        }

        var handled = true;
        switch (e.Key)
        {
            case Key.Delete:
                _viewModel.DeleteCommand.Execute(null);
                break;
            case Key.F2:
                _viewModel.RenameCommand.Execute(null);
                break;
            case Key.System when e.SystemKey == Key.Up && Keyboard.Modifiers == ModifierKeys.Alt:
                _viewModel.MoveUpCommand.Execute(null);
                break;
            case Key.System when e.SystemKey == Key.Down && Keyboard.Modifiers == ModifierKeys.Alt:
                _viewModel.MoveDownCommand.Execute(null);
                break;
            case Key.Enter when _viewModel.EditorPhrase is not null:
                NameBox.Focus();
                break;
            default:
                handled = false;
                break;
        }

        e.Handled = handled;
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                _viewModel.ClearSearchCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Down or Key.Enter:
                Tree.Focus();
                e.Handled = true;
                break;
        }
    }

    private void OnRightPanelSizeChanged(object sender, SizeChangedEventArgs e) =>
        SetValue(s_showsHorizonKey, e.NewSize.Height >= HorizonMinimumHeight);

    private void OnEditorScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        // Inner scrollers (the phrase text) report here too.
        if (ReferenceEquals(e.OriginalSource, EditorScroller) && e.ViewportHeightChange != 0)
        {
            FitEditor();
        }
    }

    private void OnEditorPartSizeChanged(object sender, SizeChangedEventArgs e) => FitEditor();

    /// <summary>
    /// Gives the editor the height of the panel, or more when the triggers leave too little for the text. Then the
    /// panel scrolls, and a long phrase still scrolls inside its own box.
    /// </summary>
    private void FitEditor()
    {
        var rows = EditorGrid.RowDefinitions;
        EditorGrid.Height = Math.Max(EditorScroller.ViewportHeight, rows.Sum(r => r.Height.IsStar ? r.MinHeight : r.ActualHeight));
    }

    private void OnOpenMenu(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.DataContext = _viewModel;
            menu.IsOpen = true;
        }
    }

    private void OnRenameFolder(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedFolder is not { } folder)
        {
            return;
        }

        // The name is edited in the list, so the row must be there: a search or a long list can hide it.
        if (!folder.IsVisible)
        {
            _viewModel.ClearSearchCommand.Execute(null);
        }

        RealizeContainer(folder)?.BringIntoView();
        _viewModel.RenameCommand.Execute(null);
    }

    private void OnRenameBoxVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox { IsVisible: true } box)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                box.Focus();
                box.SelectAll();
            });
        }
    }

    private void OnRenameBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape && sender is TextBox { DataContext: FolderViewModel folder })
        {
            // Esc puts the old name back; Enter keeps the new one.
            folder.EndRename(cancel: e.Key == Key.Escape);
            OnFocusNode(this, folder);
            e.Handled = true;
        }
    }

    private void OnRenameBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: FolderViewModel { IsRenaming: true } folder })
        {
            folder.EndRename(cancel: false);
        }
    }

    private void OnTreeRightMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Right-click selects the item first, so the context menu acts on what the user clicked.
        if (FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject) is { } item)
        {
            // Through the view model: a value set on the row itself would replace its binding.
            if (item.DataContext is TreeNodeViewModel node)
            {
                node.IsSelected = true;
            }

            item.Focus();
        }
    }

    private void OnTreeMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(Tree);
        _dragCandidate = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject)?.DataContext as TreeNodeViewModel;
    }

    private void OnTreeMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null || _dragCandidate.IsReadOnly)
        {
            return;
        }

        var delta = e.GetPosition(Tree) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var node = _dragCandidate;
        _dragCandidate = null;
        DragDrop.DoDragDrop(Tree, new DataObject(typeof(TreeNodeViewModel), node), DragDropEffects.Move);
    }

    private static (TreeNodeViewModel Target, DropPosition Position)? DropTarget(DragEventArgs e)
    {
        var item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
        if (item?.DataContext is not TreeNodeViewModel target)
        {
            return null;
        }

        var header = (FrameworkElement?)item.Template.FindName("PART_Header", item) ?? item;
        var y = e.GetPosition(header).Y;
        var height = Math.Max(1, header.ActualHeight);
        var position = target is FolderViewModel
            ? (y < height * 0.25 ? DropPosition.Before : y > height * 0.75 ? DropPosition.After : DropPosition.Inside)
            : (y < height / 2 ? DropPosition.Before : DropPosition.After);
        return (target, position);
    }

    private void OnTreeDragOver(object sender, DragEventArgs e)
    {
        var node = e.Data.GetData(typeof(TreeNodeViewModel)) as TreeNodeViewModel;
        var drop = DropTarget(e);
        var allowed = node is not null && drop is { } d && MainViewModel.CanMove(node, d.Target, d.Position);
        e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None;
        if (allowed && FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject) is { } item)
        {
            ShowDropIndicator(item, drop!.Value.Position);
        }
        else
        {
            HideDropIndicator();
        }

        e.Handled = true;
    }

    private void OnTreeDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires when the pointer moves between rows; hide only when it leaves the tree.
        var position = e.GetPosition(Tree);
        if (position.X < 0 || position.Y < 0 || position.X >= Tree.ActualWidth || position.Y >= Tree.ActualHeight)
        {
            HideDropIndicator();
        }
    }

    private void OnTreeDrop(object sender, DragEventArgs e)
    {
        HideDropIndicator();
        if (e.Data.GetData(typeof(TreeNodeViewModel)) is TreeNodeViewModel node && DropTarget(e) is { } drop)
        {
            _viewModel.Move(node, drop.Target, drop.Position);
        }

        e.Handled = true;
    }

    private void ShowDropIndicator(TreeViewItem item, DropPosition position)
    {
        var header = (FrameworkElement?)item.Template.FindName("PART_Header", item) ?? item;
        if (_dropIndicator is { } current && ReferenceEquals(current.AdornedElement, header))
        {
            current.Position = position;
            return;
        }

        HideDropIndicator();
        if (AdornerLayer.GetAdornerLayer(header) is { } layer)
        {
            _dropIndicator = new DropIndicatorAdorner(header, position, TryFindResource("Velotext.DropLine") as Brush ?? SystemColors.HighlightBrush);
            layer.Add(_dropIndicator);
        }
    }

    private void HideDropIndicator()
    {
        if (_dropIndicator is { } indicator)
        {
            AdornerLayer.GetAdornerLayer(indicator.AdornedElement)?.Remove(indicator);
            _dropIndicator = null;
        }
    }
}
