using System;
using System.Collections.Generic;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public class ChangeTreeNodeToggleButton : ToggleButton
    {
        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
                DataContext is ViewModels.ChangeTreeNode { IsFolder: true } node)
            {
                var container = this.FindAncestorOfType<ChangeCollectionContainer>();
                if (container != null)
                    container.SelectedItem = node;

                var tree = this.FindAncestorOfType<ChangeCollectionView>();
                tree?.ToggleNodeIsExpanded(node);
            }

            e.Handled = true;
        }
    }

    public class ChangeCollectionContainer : ListBoxEx
    {
        protected override Type StyleKeyOverride => typeof(ListBox);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (SelectedItems is [ViewModels.ChangeTreeNode node] && e.KeyModifiers == KeyModifiers.None)
            {
                if (e.Key == Key.Left)
                {
                    if (node.IsExpanded && node.IsFolder)
                    {
                        this.FindAncestorOfType<ChangeCollectionView>()?.ToggleNodeIsExpanded(node);
                        e.Handled = true;
                    }
                    else if (FindParent(node) is { } parent)
                    {
                        Select(parent);
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.Right && node.IsFolder)
                {
                    if (!node.IsExpanded)
                    {
                        this.FindAncestorOfType<ChangeCollectionView>()?.ToggleNodeIsExpanded(node);
                        e.Handled = true;
                    }
                    else if (node.Children.Count > 0)
                    {
                        Select(node.Children[0]);
                        e.Handled = true;
                    }
                }
            }

            if (!e.Handled)
                base.OnKeyDown(e);
        }

        private ViewModels.ChangeTreeNode FindParent(ViewModels.ChangeTreeNode item)
        {
            if (item.Depth == 0)
                return null;

            var idx = Items.IndexOf(item);
            if (idx < 1)
                return null;

            for (var i = idx - 1; i >= 0; i--)
            {
                if (Items[i] is ViewModels.ChangeTreeNode node && node.Depth < item.Depth)
                    return node;
            }

            return null;
        }
    }

    public partial class ChangeCollectionView : UserControl
    {
        public static readonly DirectProperty<ChangeCollectionView, bool> IsUnstagedChangeProperty =
            AvaloniaProperty.RegisterDirect<ChangeCollectionView, bool>(
                nameof(IsUnstagedChange),
                static o => o.IsUnstagedChange,
                static (o, v) => o.IsUnstagedChange = v);

        public bool IsUnstagedChange
        {
            get => _isUnstagedChange;
            set => SetAndRaise(IsUnstagedChangeProperty, ref _isUnstagedChange, value);
        }

        public static readonly DirectProperty<ChangeCollectionView, Models.ChangeViewMode> ViewModeProperty =
            AvaloniaProperty.RegisterDirect<ChangeCollectionView, Models.ChangeViewMode>(
                nameof(ViewMode),
                static o => o.ViewMode,
                static (o, v) => o.ViewMode = v);

        public Models.ChangeViewMode ViewMode
        {
            get => _viewMode;
            set => SetAndRaise(ViewModeProperty, ref _viewMode, value);
        }

        public static readonly DirectProperty<ChangeCollectionView, bool> EnableCompactFoldersProperty =
            AvaloniaProperty.RegisterDirect<ChangeCollectionView, bool>(
                nameof(EnableCompactFolders),
                static o => o.EnableCompactFolders,
                static (o, v) => o.EnableCompactFolders = v);

        public bool EnableCompactFolders
        {
            get => _enableCompactFolders;
            set => SetAndRaise(EnableCompactFoldersProperty, ref _enableCompactFolders, value);
        }

        public static readonly DirectProperty<ChangeCollectionView, List<Models.Change>> ChangesProperty =
            AvaloniaProperty.RegisterDirect<ChangeCollectionView, List<Models.Change>>(
                nameof(Changes),
                static o => o.Changes,
                static (o, v) => o.Changes = v);

        public List<Models.Change> Changes
        {
            get => _changes;
            set => SetAndRaise(ChangesProperty, ref _changes, value);
        }

        public static readonly DirectProperty<ChangeCollectionView, List<Models.Change>> SelectedChangesProperty =
            AvaloniaProperty.RegisterDirect<ChangeCollectionView, List<Models.Change>>(
                nameof(SelectedChanges),
                static o => o.SelectedChanges,
                static (o, v) => o.SelectedChanges = v);

        public List<Models.Change> SelectedChanges
        {
            get => _selectedChanges;
            set => SetAndRaise(SelectedChangesProperty, ref _selectedChanges, value);
        }

        public static readonly RoutedEvent<RoutedEventArgs> ChangeDoubleTappedEvent =
            RoutedEvent.Register<ChangeCollectionView, RoutedEventArgs>(nameof(ChangeDoubleTapped), RoutingStrategies.Tunnel | RoutingStrategies.Bubble);

        public event EventHandler<RoutedEventArgs> ChangeDoubleTapped
        {
            add { AddHandler(ChangeDoubleTappedEvent, value); }
            remove { RemoveHandler(ChangeDoubleTappedEvent, value); }
        }

        public ChangeCollectionView()
        {
            InitializeComponent();

            // Snapshot the selection before anything else reacts to the press.
            // The ListBox collapses a multi-selection down to the pressed row while
            // handling PointerPressed, so reading it from the row handler afterwards
            // would only ever see a single change and drags would lose the selection.
            AddHandler(PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Tunnel);
        }

        public void ToggleNodeIsExpanded(ViewModels.ChangeTreeNode node)
        {
            if (Content is ViewModels.ChangeCollectionAsTree tree && node.IsFolder)
            {
                node.IsExpanded = !node.IsExpanded;

                var depth = node.Depth;
                var idx = tree.Rows.IndexOf(node);
                if (idx == -1)
                    return;

                if (node.IsExpanded)
                {
                    var subrows = new List<ViewModels.ChangeTreeNode>();
                    MakeTreeRows(subrows, node.Children);
                    tree.Rows.InsertRange(idx + 1, subrows);
                }
                else
                {
                    var removeCount = 0;
                    for (int i = idx + 1; i < tree.Rows.Count; i++)
                    {
                        var row = tree.Rows[i];
                        if (row.Depth <= depth)
                            break;

                        removeCount++;
                    }

                    tree.Rows.RemoveRange(idx + 1, removeCount);
                }
            }
        }

        public Models.Change GetNextChangeWithoutSelection()
        {
            var selected = _selectedChanges;
            var changes = Changes;
            if (selected == null || selected.Count == 0)
                return changes.Count > 0 ? changes[0] : null;
            if (selected.Count == changes.Count)
                return null;

            var set = new HashSet<string>();
            foreach (var c in selected)
            {
                if (!c.IsConflicted)
                    set.Add(c.Path);
            }

            if (Content is ViewModels.ChangeCollectionAsTree tree)
            {
                var lastUnselected = -1;
                for (int i = tree.Rows.Count - 1; i >= 0; i--)
                {
                    var row = tree.Rows[i];
                    if (!row.IsFolder)
                    {
                        if (set.Contains(row.FullPath))
                        {
                            if (lastUnselected == -1)
                                continue;

                            break;
                        }

                        lastUnselected = i;
                    }
                }

                if (lastUnselected != -1)
                    return tree.Rows[lastUnselected].Change;
            }
            else
            {
                var lastUnselected = -1;
                for (int i = changes.Count - 1; i >= 0; i--)
                {
                    if (set.Contains(changes[i].Path))
                    {
                        if (lastUnselected == -1)
                            continue;

                        break;
                    }

                    lastUnselected = i;
                }

                if (lastUnselected != -1)
                    return changes[lastUnselected];
            }

            return null;
        }

        public void TakeFocus()
        {
            var container = this.FindDescendantOfType<ChangeCollectionContainer>();
            if (container is { IsFocused: false })
                container.Focus();
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == ViewModeProperty)
                UpdateDataSource(true);
            else if (change.Property == ChangesProperty)
                UpdateDataSource(false);
            else if (change.Property == SelectedChangesProperty)
                UpdateSelection();

            if (change.Property == EnableCompactFoldersProperty && ViewMode == Models.ChangeViewMode.Tree)
                UpdateDataSource(true);
        }

        private void OnRowDataContextChanged(object sender, EventArgs e)
        {
            if (sender is not Control { DataContext: { } ctx } control)
                return;

            if (ctx is ViewModels.ChangeTreeNode node)
            {
                if (node.Change is { } c)
                    UpdateRowTips(control, c);
                else
                    ToolTip.SetTip(control, node.FullPath);
            }
            else if (ctx is Models.Change change)
            {
                UpdateRowTips(control, change);
            }
            else
            {
                ToolTip.SetTip(control, null);
            }
        }

        private void OnRowDoubleTapped(object sender, TappedEventArgs e)
        {
            if (sender is not Control { DataContext: { } ctx })
                return;

            if (ctx is ViewModels.ChangeTreeNode node)
            {
                if (node.IsFolder)
                {
                    var posX = e.GetPosition(this).X;
                    if (posX < node.Depth * 16 + 16)
                        return;

                    ToggleNodeIsExpanded(node);
                }
                else
                {
                    RaiseEvent(new RoutedEventArgs(ChangeDoubleTappedEvent));
                }
            }
            else if (ctx is Models.Change)
            {
                RaiseEvent(new RoutedEventArgs(ChangeDoubleTappedEvent));
            }
        }

        private void OnRowSelectionChanged(object sender, SelectionChangedEventArgs _)
        {
            if (_disableSelectionChangingEvent)
                return;

            _disableSelectionChangingEvent = true;

            var selected = new List<Models.Change>();
            if (sender is ListBox { SelectedItems: { } selectedItems })
            {
                foreach (var item in selectedItems)
                {
                    if (item is Models.Change c)
                        selected.Add(c);
                    else if (item is ViewModels.ChangeTreeNode node)
                        CollectChangesInNode(selected, node);
                }
            }

            var old = SelectedChanges ?? [];
            if (old.Count != selected.Count)
            {
                SelectedChanges = selected;
            }
            else
            {
                bool allEquals = true;
                foreach (var c in old)
                {
                    if (!selected.Contains(c))
                    {
                        allEquals = false;
                        break;
                    }
                }

                if (!allEquals)
                    SelectedChanges = selected;
            }

            _disableSelectionChangingEvent = false;
        }

        private void MakeTreeRows(List<ViewModels.ChangeTreeNode> rows, List<ViewModels.ChangeTreeNode> nodes)
        {
            foreach (var node in nodes)
            {
                rows.Add(node);

                if (!node.IsExpanded || !node.IsFolder)
                    continue;

                MakeTreeRows(rows, node.Children);
            }
        }

        private void UpdateDataSource(bool onlyViewModeChange)
        {
            _disableSelectionChangingEvent = !onlyViewModeChange;

            var changes = _changes;
            if (changes == null || changes.Count == 0)
            {
                Content = null;
                _disableSelectionChangingEvent = false;
                return;
            }

            var selected = _selectedChanges ?? [];
            if (ViewMode == Models.ChangeViewMode.Tree)
            {
                var oldFolded = new HashSet<string>();
                if (Content is ViewModels.ChangeCollectionAsTree oldTree)
                {
                    foreach (var row in oldTree.Rows)
                    {
                        if (row.IsFolder && !row.IsExpanded)
                            oldFolded.Add(row.FullPath);
                    }
                }

                var tree = new ViewModels.ChangeCollectionAsTree();
                tree.Tree = ViewModels.ChangeTreeNode.Build(changes, oldFolded, EnableCompactFolders);

                var rows = new List<ViewModels.ChangeTreeNode>();
                MakeTreeRows(rows, tree.Tree);
                tree.Rows.AddRange(rows);

                if (selected.Count > 0)
                {
                    var sets = new HashSet<Models.Change>(selected);
                    var nodes = new List<ViewModels.ChangeTreeNode>();
                    foreach (var row in tree.Rows)
                    {
                        if (row.Change != null && sets.Contains(row.Change))
                            nodes.Add(row);
                    }

                    tree.SelectedRows.AddRange(nodes);
                }

                Content = tree;
            }
            else if (ViewMode == Models.ChangeViewMode.Grid)
            {
                var grid = new ViewModels.ChangeCollectionAsGrid();
                grid.Changes.AddRange(changes);
                if (selected.Count > 0)
                    grid.SelectedChanges.AddRange(selected);

                Content = grid;
            }
            else
            {
                var list = new ViewModels.ChangeCollectionAsList();
                list.Changes.AddRange(changes);
                if (selected.Count > 0)
                    list.SelectedChanges.AddRange(selected);

                Content = list;
            }

            _disableSelectionChangingEvent = false;
        }

        private void UpdateSelection()
        {
            if (_disableSelectionChangingEvent)
                return;

            _disableSelectionChangingEvent = true;

            var selected = _selectedChanges ?? [];
            if (Content is ViewModels.ChangeCollectionAsTree tree)
            {
                tree.SelectedRows.Clear();

                if (selected.Count > 0)
                {
                    var sets = new HashSet<Models.Change>(selected);
                    var nodes = new List<ViewModels.ChangeTreeNode>();
                    foreach (var row in tree.Rows)
                    {
                        if (row.Change != null && sets.Contains(row.Change))
                            nodes.Add(row);
                    }

                    tree.SelectedRows.AddRange(nodes);
                }
            }
            else if (Content is ViewModels.ChangeCollectionAsGrid grid)
            {
                grid.SelectedChanges.Clear();
                if (selected.Count > 0)
                    grid.SelectedChanges.AddRange(selected);
            }
            else if (Content is ViewModels.ChangeCollectionAsList list)
            {
                list.SelectedChanges.Clear();
                if (selected.Count > 0)
                    list.SelectedChanges.AddRange(selected);
            }

            _disableSelectionChangingEvent = false;
        }

        private void CollectChangesInNode(List<Models.Change> outs, ViewModels.ChangeTreeNode node)
        {
            if (node.IsFolder)
            {
                foreach (var child in node.Children)
                    CollectChangesInNode(outs, child);
            }
            else if (!outs.Contains(node.Change))
            {
                outs.Add(node.Change);
            }
        }

        private void UpdateRowTips(Control control, Models.Change change)
        {
            var tip = new TextBlock() { TextWrapping = TextWrapping.Wrap };
            tip.Inlines!.Add(new Run(change.Path));
            tip.Inlines!.Add(new Run(" • ") { Foreground = Brushes.Gray });
            tip.Inlines!.Add(new Run(IsUnstagedChange ? change.WorkTreeDesc : change.IndexDesc) { Foreground = Brushes.Gray });
            if (change.IsConflicted)
            {
                tip.Inlines!.Add(new Run(" • ") { Foreground = Brushes.Gray });
                tip.Inlines!.Add(new Run(change.ConflictDesc) { Foreground = Brushes.Gray });
            }

            ToolTip.SetTip(control, tip);
        }

        private void OnPreviewPointerPressed(object sender, PointerPressedEventArgs e)
        {
            var selected = _selectedChanges;
            _selectionAtPress = selected is { Count: > 0 } ? new List<Models.Change>(selected) : [];
        }

        private void OnRowPointerPressed(object sender, PointerPressedEventArgs e)
        {
            ResetDragState();

            if (sender is not Control control || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
                return;

            var pressed = new List<Models.Change>();
            switch (control.DataContext)
            {
                case ViewModels.ChangeTreeNode { IsFolder: true } folder:
                    CollectChangesInNode(pressed, folder);
                    break;
                case ViewModels.ChangeTreeNode { Change: { } nodeChange }:
                    pressed.Add(nodeChange);
                    break;
                case Models.Change change:
                    pressed.Add(change);
                    break;
            }

            if (pressed.Count == 0)
                return;

            _pressed = true;
            _pressedEvent = e;

            var cmdKey = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
            var hasModifier = e.KeyModifiers.HasFlag(cmdKey) || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            var selection = _selectionAtPress ?? [];

            if (!hasModifier && selection.Count > pressed.Count && IsSubsetOf(pressed, selection))
            {
                // Pressing inside an existing multi-selection starts a drag of the whole
                // selection. Swallow the press so the ListBox keeps it, and collapse to the
                // pressed row on release instead if no drag turned out to be happening.
                _pressedChanges = new List<Models.Change>(selection);
                _collapseSelectionTo = pressed;
                e.Handled = true;
            }
            else
            {
                _pressedChanges = pressed;
            }
        }

        private void OnRowPointerReleased(object sender, PointerReleasedEventArgs e)
        {
            if (_pressed && !_dragStarted && _collapseSelectionTo is { Count: > 0 } collapse)
                SelectedChanges = collapse;

            ResetDragState();
        }

        private async void OnRowPointerMoved(object sender, PointerEventArgs e)
        {
            if (!_pressed || _dragStarted || _pressedEvent == null || sender is not Control control)
                return;

            if (_pressedChanges is not { Count: > 0 } payload)
                return;

            var delta = e.GetPosition(control) - _pressedEvent.GetPosition(control);
            if (delta.X * delta.X + delta.Y * delta.Y < 64)
                return;

            _dragStarted = true;
            _collapseSelectionTo = null;

            // The payload never leaves the process, so hand the changes over directly
            // instead of encoding paths into the clipboard format - a path is allowed to
            // contain any separator we could pick.
            s_dragging = payload;

            var data = new DataTransfer();
            data.Add(DataTransferItem.Create(s_dndFormat, IsUnstagedChange ? "unstaged" : "staged"));

            try
            {
                await DragDrop.DoDragDropAsync(_pressedEvent, data, DragDropEffects.Move);
            }
            finally
            {
                if (ReferenceEquals(s_dragging, payload))
                    s_dragging = null;

                ResetDragState();
            }
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            e.DragEffects = CanAcceptDrop(e) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private async void OnDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;

            if (!CanAcceptDrop(e))
                return;

            var dragged = s_dragging;
            s_dragging = null;
            ResetDragState();

            var vm = DataContext as ViewModels.WorkingCopy ??
                     this.FindAncestorOfType<WorkingCopy>()?.DataContext as ViewModels.WorkingCopy;
            if (vm == null)
                return;

            // Re-resolve against the live lists - the working copy may have been refreshed
            // while the drag was in flight, leaving the dragged instances stale.
            var paths = new HashSet<string>();
            foreach (var c in dragged)
                paths.Add(c.Path);

            var source = IsUnstagedChange ? vm.Staged : vm.Unstaged;
            var targets = new List<Models.Change>();
            foreach (var c in source)
            {
                if (paths.Contains(c.Path))
                    targets.Add(c);
            }

            if (targets.Count == 0)
                return;

            if (IsUnstagedChange)
                await vm.UnstageChangesAsync(targets, null);
            else
                await vm.StageChangesAsync(targets, null);
        }

        private bool CanAcceptDrop(DragEventArgs e)
        {
            if (s_dragging is not { Count: > 0 })
                return false;

            if (e.DataTransfer.TryGetValue(s_dndFormat) is not { Length: > 0 } source)
                return false;

            // Only the opposite view accepts the drop.
            return source.Equals("unstaged", StringComparison.Ordinal) != IsUnstagedChange;
        }

        private void ResetDragState()
        {
            _pressed = false;
            _dragStarted = false;
            _pressedEvent = null;
            _pressedChanges = null;
            _collapseSelectionTo = null;
        }

        private static bool IsSubsetOf(List<Models.Change> subset, List<Models.Change> superset)
        {
            var paths = new HashSet<string>();
            foreach (var c in superset)
                paths.Add(c.Path);

            foreach (var c in subset)
            {
                if (!paths.Contains(c.Path))
                    return false;
            }

            return true;
        }

        private static readonly DataFormat<string> s_dndFormat = DataFormat.CreateStringApplicationFormat("sourcegit-dnd-local-changes");
        private static List<Models.Change> s_dragging = null;

        private bool _isUnstagedChange = false;
        private Models.ChangeViewMode _viewMode = Models.ChangeViewMode.Tree;
        private bool _enableCompactFolders = false;
        private List<Models.Change> _changes = null;
        private List<Models.Change> _selectedChanges = null;
        private bool _disableSelectionChangingEvent = false;

        private bool _pressed = false;
        private bool _dragStarted = false;
        private PointerPressedEventArgs _pressedEvent = null;
        private List<Models.Change> _pressedChanges = null;
        private List<Models.Change> _collapseSelectionTo = null;
        private List<Models.Change> _selectionAtPress = null;
    }
}
