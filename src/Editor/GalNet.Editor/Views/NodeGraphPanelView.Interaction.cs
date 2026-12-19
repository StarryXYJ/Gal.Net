using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;
using GalNet.Editor.Controls;
using GalNet.Editor.ViewModels;
using Serilog;

namespace GalNet.Editor.Views;

public partial class NodeGraphPanelView
{
    private void OnViewportPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Focus();
        _isPointerInsideGraph = true;
        _lastViewportPointerPosition = e.GetPosition(Viewport);
        UpdatePendingConnection(_lastViewportPointerPosition);

        if (!e.GetCurrentPoint(Viewport).Properties.IsLeftButtonPressed
            || _pendingConnector is not null
            || (!ReferenceEquals(e.Source, GraphCanvas) && !ReferenceEquals(e.Source, Viewport)))
            return;

        _isSelecting = true;
        _selectionMoved = false;
        _selectionStartWorld = ViewportToWorld(_lastViewportPointerPosition);
        Workspace?.ClearSelection();
        UpdateSelectionRectangle(_selectionStartWorld, _selectionStartWorld);
        e.Pointer.Capture(Viewport);
        e.Handled = true;
    }

    private void OnViewportPointerMoved(object? sender, PointerEventArgs e)
    {
        _isPointerInsideGraph = true;
        _lastViewportPointerPosition = e.GetPosition(Viewport);
        UpdatePendingConnection(_lastViewportPointerPosition);

        if (_isSelecting)
        {
            var currentWorld = ViewportToWorld(_lastViewportPointerPosition);
            _selectionMoved = _selectionMoved
                || Math.Abs(currentWorld.X - _selectionStartWorld.X) > 4
                || Math.Abs(currentWorld.Y - _selectionStartWorld.Y) > 4;
            UpdateSelectionRectangle(_selectionStartWorld, currentWorld);
            e.Handled = true;
        }
    }

    private void OnViewportPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _lastViewportPointerPosition = e.GetPosition(Viewport);

        if (_isSelecting)
        {
            CompleteSelection(ViewportToWorld(_lastViewportPointerPosition));
            _isSelecting = false;
            SelectionRectangle.IsVisible = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (_pendingConnector is not null)
        {
            if (_previewTargetConnector is not null)
            {
                RunGraphAction(workspace => workspace.Connect(_pendingConnector, _previewTargetConnector));
            }
            else if (_pendingConnector.Kind == GraphConnectorKind.Output)
            {
                ShowCreateNodeMenu(ViewportToWorld(_lastViewportPointerPosition), _pendingConnector);
            }

            ClearPendingConnection();
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        else
        {
            ClearPendingConnection();
        }
    }

    private void UpdateSelectionRectangle(Point start, Point end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        var width = Math.Abs(end.X - start.X);
        var height = Math.Abs(end.Y - start.Y);

        Canvas.SetLeft(SelectionRectangle, left);
        Canvas.SetTop(SelectionRectangle, top);
        SelectionRectangle.Width = width;
        SelectionRectangle.Height = height;
        SelectionRectangle.IsVisible = true;
    }

    private void CompleteSelection(Point end)
    {
        if (!_selectionMoved)
        {
            Workspace?.ClearSelection();
            return;
        }

        var rect = new Rect(_selectionStartWorld, end).Normalize();
        var selected = Workspace?.Nodes
            .Where(node => rect.Intersects(new Rect(
                node.X,
                node.Y,
                GraphLayoutMetrics.NodeWidth,
                GraphLayoutMetrics.GetNodeHeight(node.InputConnectors.Count, node.OutputConnectors.Count))))
            .ToList() ?? [];

        if (selected.Count > 0)
            Workspace?.SelectNodes(selected);
        else
            Workspace?.ClearSelection();
    }

    private void OnViewportRightTapped(object? sender, TappedEventArgs e)
    {
        _lastViewportPointerPosition = e.GetPosition(Viewport);
        if (Workspace?.SelectedNodes.Count > 1)
        {
            ShowSelectionMenu();
            e.Handled = true;
            return;
        }

        ShowCreateNodeMenu(ViewportToWorld(_lastViewportPointerPosition), null);
        e.Handled = true;
    }

    private void OnViewportPointerEntered(object? sender, PointerEventArgs e)
    {
        _isPointerInsideGraph = true;
        _lastViewportPointerPosition = e.GetPosition(Viewport);
    }

    private void OnViewportPointerExited(object? sender, PointerEventArgs e)
    {
        _isPointerInsideGraph = false;
    }

    private void OnNodePointerPressed(object? sender, GraphNodePointerPressedEventArgs e)
    {
        if (!e.OriginalEventArgs.GetCurrentPoint(sender as Avalonia.Controls.Control).Properties.IsLeftButtonPressed)
            return;

        if (Workspace is null || Workspace.UndoRedoHistory.IsBusy)
            return;

        Focus();
        if (e.OriginalEventArgs.KeyModifiers.HasFlag(KeyModifiers.Control) || e.OriginalEventArgs.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            Workspace.SelectNode(e.Node, additive: true); e.OriginalEventArgs.Handled = true; return;
        }
        var wasSelected = e.Node.IsSelected;
        if (!wasSelected)
            Workspace.SelectNode(e.Node);

        _draggedNode = e.Node;
        _dragPointer = e.OriginalEventArgs.Pointer;
        _dragWorkspace = Workspace;
        _nodeDragMoved = false;
        _dragStartWorld = ViewportToWorld(e.OriginalEventArgs.GetPosition(Viewport));
        _dragStartPositions.Clear();
        var dragNodes = wasSelected ? Workspace.SelectedNodes.ToList() : [e.Node];
        foreach (var node in dragNodes)
            _dragStartPositions[node] = new Point(node.X, node.Y);

        e.OriginalEventArgs.Pointer.Capture(sender as Avalonia.Controls.Control);
        e.OriginalEventArgs.Handled = true;
    }

    private void OnNodePointerMoved(object? sender, PointerEventArgs e)
    {
        _lastViewportPointerPosition = e.GetPosition(Viewport);

        if (_draggedNode is null)
            return;

        if (!e.GetCurrentPoint(Viewport).Properties.IsLeftButtonPressed)
        {
            CancelInteraction();
            e.Handled = true;
            return;
        }

        var current = ViewportToWorld(_lastViewportPointerPosition);
        var deltaX = current.X - _dragStartWorld.X;
        var deltaY = current.Y - _dragStartWorld.Y;
        if (!_nodeDragMoved && Math.Abs(deltaX) < 2 && Math.Abs(deltaY) < 2)
            return;

        _nodeDragMoved = true;
        foreach (var (node, start) in _dragStartPositions)
        {
            node.X = Math.Clamp(start.X + deltaX, 0, GraphCanvas.Width - GraphLayoutMetrics.NodeWidth);
            node.Y = Math.Clamp(
                start.Y + deltaY,
                0,
                GraphCanvas.Height - GraphLayoutMetrics.GetNodeHeight(node.InputConnectors.Count, node.OutputConnectors.Count));
        }
        e.Handled = true;
    }

    private void OnNodePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left)
            return;

        EndNodeDrag(e.Pointer);
        e.Handled = true;
    }

    private void EndNodeDrag(IPointer pointer)
    {
        if (_draggedNode is not null && _nodeDragMoved)
            RunGraphAction(workspace => workspace.CommitNodePositions());
        _draggedNode = null;
        _dragWorkspace = null;
        _dragPointer = null;
        _nodeDragMoved = false;
        _dragStartPositions.Clear();
        pointer.Capture(null);
    }

    private void CancelInteraction()
    {
        _dragWorkspace?.CancelNodeDrag();
        var pointer = _dragPointer;
        _draggedNode = null;
        _dragWorkspace = null;
        _dragPointer = null;
        _nodeDragMoved = false;
        _dragStartPositions.Clear();
        _isSelecting = false;
        SelectionRectangle.IsVisible = false;
        ClearPendingConnection();
        pointer?.Capture(null);
    }

    private async Task RunGraphAction(Func<EditorWorkspaceViewModel, Task> action)
    {
        if (Workspace is not { } workspace) return;
        try { await action(workspace); }
        catch (Exception failure) { workspace.CancelNodeDrag(); workspace.ReportGraphError(failure); }
    }
    private void RunGraphAction(Action<EditorWorkspaceViewModel> action)
    {
        if (Workspace is not { } workspace) return;
        try { action(workspace); }
        catch (Exception failure) { workspace.CancelNodeDrag(); workspace.ReportGraphError(failure); }
    }

}
