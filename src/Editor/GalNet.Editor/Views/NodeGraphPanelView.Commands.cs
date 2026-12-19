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
    private void OnNodeDoubleTapped(object? sender, GraphNodeEventArgs e)
    {
        Workspace?.OpenGroupEditor(e.Node);
        e.OriginalEventArgs.Handled = true;
    }

    private void OnNodeRightTapped(object? sender, GraphNodeEventArgs e)
    {
        if (sender is not Avalonia.Controls.Control control)
            return;

        if (Workspace is null)
            return;

        if (e.Node.IsSelected && Workspace.SelectedNodes.Count > 1)
        {
            ShowSelectionMenu(control, e.Node);
            e.OriginalEventArgs.Handled = true;
            return;
        }

        Workspace.SelectNode(e.Node);

        var menu = new MenuFlyout();
        AddDebugJump(menu, e.Node);
        var deleteItem = new MenuItem
        {
            Header = Workspace.Localize(e.Node.CanDelete ? "Graph.Menu.Delete" : "Graph.Menu.CannotDeleteEntry"),
            IsEnabled = e.Node.CanDelete
        };
        deleteItem.Click += async (_, _) => await RunGraphAction(async workspace => await workspace.DeleteNodeAsync(e.Node));
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        AddGraphActions(menu);
        menu.Items.Add(new Separator());
        menu.Items.Add(deleteItem);
        menu.Placement = PlacementMode.Pointer;
        menu.ShowAt(control, true);
        e.OriginalEventArgs.Handled = true;
    }

    private void OnEdgePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Avalonia.Controls.Control { DataContext: GraphEdge edge })
            return;

        if (!e.GetCurrentPoint(sender as Avalonia.Controls.Control).Properties.IsLeftButtonPressed)
            return;

        Focus();
        Workspace?.SelectEdge(edge);
        e.Handled = true;
    }

    private void OnEdgeRightTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Avalonia.Controls.Control { DataContext: GraphEdge edge } control)
            return;

        Focus();
        Workspace?.SelectEdge(edge);

        var menu = new MenuFlyout();
        var deleteItem = new MenuItem { Header = Workspace?.Localize("Graph.Menu.Delete") ?? "Delete" };
        deleteItem.Click += (_, _) => RunGraphAction(workspace => workspace.DeleteEdge(edge));
        AddGraphActions(menu);
        menu.Items.Add(new Separator());
        menu.Items.Add(deleteItem);
        menu.Placement = PlacementMode.Pointer;
        menu.ShowAt(control, true);
        e.Handled = true;
    }

    private void ShowSelectionMenu(Avalonia.Controls.Control? target = null, GraphNode? debugTarget = null)
    {
        var menu = new MenuFlyout();
        if (debugTarget is not null) AddDebugJump(menu, debugTarget);
        var deleteItem = new MenuItem { Header = Workspace?.Localize("Graph.Menu.Delete") ?? "Delete" };
        deleteItem.Click += async (_, _) => await RunGraphAction(async workspace => await workspace.DeleteSelectionAsync());
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        AddGraphActions(menu);
        menu.Items.Add(new Separator());
        menu.Items.Add(deleteItem);
        menu.Placement = PlacementMode.Pointer;
        menu.ShowAt(target ?? Viewport, true);
    }

    private void AddDebugJump(MenuFlyout menu, GraphNode node)
    {
        if (node.NodeKind != GraphNodeKind.LinearGroup || Workspace?.ExternalDebug is not { } debug) return;
        var jump = new MenuItem { Header = Workspace.Localize("Debug.Jump"), IsEnabled = debug.CanLocate };
        jump.Click += async (_, _) => await debug.SeekAsync(node.Id);
        menu.Items.Add(jump);
        var isolated = new MenuItem { Header = Workspace.Localize("Debug.IsolatedStart"), IsEnabled = debug.CanLocate };
        isolated.Click += async (_, _) => await debug.SeekAsync(node.Id, initialScene: true);
        menu.Items.Add(isolated);
    }

    private void OnConnectorPointerPressed(object? sender, GraphConnectorPointerPressedEventArgs e)
    {
        if (!e.OriginalEventArgs.GetCurrentPoint(sender as Avalonia.Controls.Control).Properties.IsLeftButtonPressed)
            return;

        _pendingConnector = e.Connector;
        Workspace?.SelectNode(e.Connector.Node);
        _lastViewportPointerPosition = e.OriginalEventArgs.GetPosition(Viewport);
        e.OriginalEventArgs.Pointer.Capture(Viewport);
        UpdatePendingConnection(_lastViewportPointerPosition);
        e.OriginalEventArgs.Handled = true;
    }

    private void OnConnectorPointerReleased(object? sender, GraphConnectorPointerReleasedEventArgs e)
    {
        if (_pendingConnector is null)
            return;

        RunGraphAction(workspace => workspace.Connect(_pendingConnector, e.Connector));
        ClearPendingConnection();
        e.OriginalEventArgs.Pointer.Capture(null);
        e.OriginalEventArgs.Handled = true;
    }

    private void UpdatePendingConnection(Point viewportPosition)
    {
        if (_pendingConnector is null)
            return;

        var start = _pendingConnector.Node.GetConnectorCenter(_pendingConnector.Kind, _pendingConnector.Index);
        var target = FindNearestConnector(viewportPosition);
        var end = target?.Node.GetConnectorCenter(target.Kind, target.Index) ?? ViewportToWorld(viewportPosition);

        SetPreviewTarget(target);
        PendingConnectionPath.Data = Geometry.Parse(CreateConnectionPath(start, end));
        PendingConnectionPath.IsVisible = true;
    }

    private GraphConnector? FindNearestConnector(Point viewportPosition)
    {
        if (_pendingConnector is null || Workspace is null)
            return null;

        GraphConnector? nearest = null;
        var nearestDistance = ConnectorSnapDistance;

        foreach (var connector in Workspace.Nodes.SelectMany(n => n.InputConnectors.Concat(n.OutputConnectors)))
        {
            if (!CanConnectPreview(_pendingConnector, connector))
                continue;

            var center = Viewport.WorldToViewport(connector.Node.GetConnectorCenter(connector.Kind, connector.Index));
            var distance = Math.Sqrt(Math.Pow(center.X - viewportPosition.X, 2) + Math.Pow(center.Y - viewportPosition.Y, 2));
            if (distance >= nearestDistance)
                continue;

            nearest = connector;
            nearestDistance = distance;
        }

        return nearest;
    }

    private static bool CanConnectPreview(GraphConnector first, GraphConnector second)
    {
        return !ReferenceEquals(first.Node, second.Node) && first.Kind != second.Kind;
    }

    private void SetPreviewTarget(GraphConnector? connector)
    {
        if (ReferenceEquals(_previewTargetConnector, connector))
            return;

        if (_previewTargetConnector is not null)
            _previewTargetConnector.IsPreviewTarget = false;

        _previewTargetConnector = connector;

        if (_previewTargetConnector is not null)
            _previewTargetConnector.IsPreviewTarget = true;
    }

    private void ClearPendingConnection()
    {
        _pendingConnector = null;
        SetPreviewTarget(null);
        PendingConnectionPath.IsVisible = false;
        PendingConnectionPath.Data = null;
    }

    private static string CreateConnectionPath(Point start, Point end)
    {
        var controlOffset = Math.Max(80, Math.Abs(end.X - start.X) * 0.5);
        return $"M {start.X},{start.Y} C {start.X + controlOffset},{start.Y} {end.X - controlOffset},{end.Y} {end.X},{end.Y}";
    }

    private void ShowCreateNodeMenu(Point position, GraphConnector? connectFrom)
    {
        var menu = new MenuFlyout();
        AddGraphActions(menu);
        AddCreateNodeMenuItem(menu, Workspace?.Localize("Graph.Menu.CreateLinearGroup") ?? "Linear Group", GraphNodeKind.LinearGroup, position, connectFrom);
        AddCreateNodeMenuItem(menu, Workspace?.Localize("Graph.Menu.CreateChoiceBranch") ?? "Choice Branch", GraphNodeKind.ChoiceBranch, position, connectFrom);
        AddCreateNodeMenuItem(menu, Workspace?.Localize("Graph.Menu.CreateConditionBranch") ?? "Condition Branch", GraphNodeKind.ConditionBranch, position, connectFrom);
        menu.Placement = PlacementMode.Pointer;
        menu.ShowAt(Viewport, true);
    }

    private void AddCreateNodeMenuItem(
        MenuFlyout menu,
        string header,
        GraphNodeKind kind,
        Point position,
        GraphConnector? connectFrom)
    {
        var item = new MenuItem { Header = header };
        item.Click += async (_, _) =>
        {
            var x = Math.Clamp(position.X, 0, GraphCanvas.Width - GraphLayoutMetrics.NodeWidth);
            var y = Math.Clamp(position.Y, 0, GraphCanvas.Height - GraphLayoutMetrics.NodeMinHeight);
            await RunGraphAction(async workspace => { await workspace.AddNodeAsync(kind, x, y, connectFrom); });

            Log.Information("Node menu created {NodeKind} at {X}, {Y}", kind, x, y);
        };
        menu.Items.Add(item);
    }

    public async Task CopySelectionAsync()
    {
        await RunGraphAction(async workspace =>
        {
            var text = workspace.CopySelection();
            if (text.Length == 0) return;
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard ?? throw new GalNet.Editor.Abstraction.Services.EditorOperationException("graph.clipboardUnavailable", "Clipboard is unavailable.");
            await clipboard.SetTextAsync(text);
        });
    }

    public async Task PasteSelectionAsync()
    {
        await RunGraphAction(async workspace =>
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard ?? throw new GalNet.Editor.Abstraction.Services.EditorOperationException("graph.clipboardUnavailable", "Clipboard is unavailable.");
            var text = await clipboard.TryGetTextAsync();
            var position = ViewportToWorld(_isPointerInsideGraph ? _lastViewportPointerPosition : new Point(Viewport.Bounds.Width / 2, Viewport.Bounds.Height / 2));
            await workspace.PasteAsync(text ?? "", Math.Clamp(position.X, 0, GraphCanvas.Width - 200), Math.Clamp(position.Y, 0, GraphCanvas.Height - 100));
        });
    }

}
