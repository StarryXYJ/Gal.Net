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
    public void FrameNodes(bool selectionOnly)
    {
        if (Workspace is not { } workspace) return;
        var nodes = (selectionOnly && workspace.SelectedNodes.Count > 0 ? workspace.SelectedNodes.AsEnumerable() : workspace.Nodes).ToArray();
        if (nodes.Length == 0) return;
        var left = nodes.Min(node => node.X); var top = nodes.Min(node => node.Y);
        var right = nodes.Max(node => node.X + GraphLayoutMetrics.NodeWidth); var bottom = nodes.Max(node => node.Y + node.LayoutHeight);
        var zoom = Math.Clamp(Math.Min((Viewport.Bounds.Width - 80) / Math.Max(1, right - left), (Viewport.Bounds.Height - 80) / Math.Max(1, bottom - top)), Viewport.MinZoom, Math.Min(1.5, Viewport.MaxZoom));
        Viewport.SetViewport(zoom, Viewport.OffsetX, Viewport.OffsetY);
        Viewport.CenterOn(new Point((left + right) / 2, (top + bottom) / 2));
    }

    private void AddGraphActions(MenuFlyout menu)
    {
        void Add(string key, string gesture, Func<Task> action, bool enabled = true)
        {
            var item = new MenuItem { Header = Workspace?.Localize(key), InputGesture = KeyGesture.Parse(gesture), IsEnabled = enabled };
            item.Click += async (_, _) => await action(); menu.Items.Add(item);
        }
        Add("Graph.Menu.Copy", "Ctrl+C", CopySelectionAsync, Workspace?.SelectedNodes.Any(node => node.CanDelete) == true);
        Add("Graph.Menu.Paste", "Ctrl+V", PasteSelectionAsync);
        Add("Graph.Menu.SelectAll", "Ctrl+A", () => { if (Workspace is { } workspace) workspace.SelectNodes(workspace.Nodes); return Task.CompletedTask; });
        Add("Graph.Menu.FrameSelection", "F", () => { FrameNodes(true); return Task.CompletedTask; });
        Add("Graph.Menu.FrameAll", "Home", () => { FrameNodes(false); return Task.CompletedTask; });
    }
    private Point ViewportToWorld(Point viewportPoint) => Viewport.ViewportToWorld(viewportPoint);

    private void ApplyViewportState()
    {
        if (_hasAppliedViewportState || Viewport.Bounds.Width <= 0 || Viewport.Bounds.Height <= 0)
            return;

        var state = Workspace?.GraphViewport;
        if (state is { OffsetX: not 0 } or { OffsetY: not 0 })
        {
            Viewport.SetViewport(state.Zoom, state.OffsetX, state.OffsetY);
        }
        else
        {
            Viewport.CenterOnWorldBounds(state?.Zoom ?? 1.15);
        }

        if (!AnyNodeVisible())
            CenterOnPrimaryNode();

        _hasAppliedViewportState = true;
    }

    private void SaveViewportState()
    {
        if (Workspace?.GraphViewport is not { } state)
            return;

        state.Zoom = Viewport.Zoom;
        state.OffsetX = Viewport.OffsetX;
        state.OffsetY = Viewport.OffsetY;
        Workspace?.SaveGraphViewport();
    }

    private bool AnyNodeVisible()
    {
        if (Workspace?.Nodes.Count is not > 0)
            return true;

        return Workspace?.Nodes.Any(node =>
        {
            var topLeft = Viewport.WorldToViewport(new Point(node.X, node.Y));
            var bottomRight = Viewport.WorldToViewport(new Point(
                node.X + GraphLayoutMetrics.NodeWidth,
                node.Y + GraphLayoutMetrics.GetNodeHeight(node.InputConnectors.Count, node.OutputConnectors.Count)));
            return bottomRight.X >= 0
                && bottomRight.Y >= 0
                && topLeft.X <= Viewport.Bounds.Width
                && topLeft.Y <= Viewport.Bounds.Height;
        }) ?? true;
    }

    private void CenterOnPrimaryNode()
    {
        var node = Workspace?.Nodes.FirstOrDefault(n => n.IsRoot)
            ?? Workspace?.Nodes.FirstOrDefault();
        if (node is null)
            return;

        Viewport.CenterOn(new Point(node.X + 94, node.Y + 48));
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ApplyViewportState();
    }
}
