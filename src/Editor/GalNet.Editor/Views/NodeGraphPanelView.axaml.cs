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

public partial class NodeGraphPanelView : UserControl
{
    private bool _syncingZoom;
    private void OnFrameAll(object? sender, Avalonia.Interactivity.RoutedEventArgs args) => FrameNodes(false);
    private void OnFrameSelection(object? sender, Avalonia.Interactivity.RoutedEventArgs args) => FrameNodes(true);
    private void OnGraphZoomChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs args)
    {
        if (_syncingZoom || Viewport is null) return;
        var center = new Point(Viewport.Bounds.Width / 2, Viewport.Bounds.Height / 2);
        var world = Viewport.ViewportToWorld(center);
        Viewport.SetViewport(args.NewValue, center.X - world.X * args.NewValue, center.Y - world.Y * args.NewValue);
    }
    private void OnGraphSearchChanged(object? sender, TextChangedEventArgs args)
    {
        if (GraphSearchResults is null) return;
        var query = GraphSearch.Text ?? "";
        GraphSearchResults.IsVisible = !string.IsNullOrWhiteSpace(query);
        GraphSearchResults.ItemsSource = Workspace?.Nodes.Where(node => node.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || node.Id.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(30).ToArray();
    }
    private void OnGraphSearchSelected(object? sender, SelectionChangedEventArgs args)
    {
        if (GraphSearchResults.SelectedItem is not GalNet.Editor.Models.Graph.GraphNode node || Workspace is null) return;
        Workspace.SelectNode(node); FrameNodes(true); GraphSearchResults.IsVisible = false;
    }
    private GraphNode? _draggedNode;
    private IPointer? _dragPointer;
    private EditorWorkspaceViewModel? _dragWorkspace;
    private readonly Dictionary<GraphNode, Point> _dragStartPositions = [];
    private GraphConnector? _pendingConnector;
    private GraphConnector? _previewTargetConnector;
    private Point _dragStartWorld;
    private Point _lastViewportPointerPosition;
    private bool _isSelecting;
    private bool _selectionMoved;
    private bool _nodeDragMoved;
    private Point _selectionStartWorld;
    private bool _isPointerInsideGraph;
    private bool _hasAppliedViewportState;
    private const double ConnectorSnapDistance = 32;

    public NodeGraphPanelView()
    {
        InitializeComponent();

        AttachedToVisualTree += (_, _) => ApplyViewportState();
        DetachedFromVisualTree += (_, _) => CancelInteraction();
        PointerCaptureLost += (_, _) => CancelInteraction();
        Viewport.ViewChanged += (_, _) =>
        {
            SaveViewportState(); _syncingZoom = true;
            GraphZoom.Value = Viewport.Zoom; GraphZoomLabel.Text = Viewport.Zoom.ToString("P0");
            _syncingZoom = false;
        };
        Viewport.SizeChanged += (_, _) => ApplyViewportState();
    }

    private EditorWorkspaceViewModel? Workspace => DataContext as EditorWorkspaceViewModel;

    private async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Source is Visual source && source.GetSelfAndVisualAncestors().Any(item => item is TextBox)) return;
        if (_draggedNode is not null || _pendingConnector is not null || _isSelecting)
        {
            if (e.Key == Key.Escape) { CancelInteraction(); e.Handled = true; }
            return;
        }
        if (e.KeyModifiers == KeyModifiers.Control && e.Key is Key.C or Key.V or Key.A)
        {
            e.Handled = true;
            if (e.Key == Key.C) await CopySelectionAsync();
            else if (e.Key == Key.V) await PasteSelectionAsync();
            else if (Workspace is { } workspace) workspace.SelectNodes(workspace.Nodes);
            return;
        }
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.F or Key.Home)
        {
            FrameNodes(e.Key == Key.F); e.Handled = true; return;
        }
        if (e.Key == Key.Escape) { CancelInteraction(); e.Handled = true; return; }
        if (e.Key != Key.Space)
        {
            if (e.Key == Key.Delete)
            {
                e.Handled = true;
                await RunGraphAction(async workspace => await workspace.DeleteSelectionAsync());
            }
            return;
        }

        if (!IsKeyboardFocusWithin || !_isPointerInsideGraph)
            return;

        ShowCreateNodeMenu(ViewportToWorld(_lastViewportPointerPosition), null);
        e.Handled = true;
    }

}
