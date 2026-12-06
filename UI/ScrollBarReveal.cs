using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace AssocClean
{
    internal static class ScrollBarReveal
    {
        static readonly DependencyProperty IsAttachedProperty =
            DependencyProperty.RegisterAttached(
                "IsAttached", typeof(bool), typeof(ScrollBarReveal), new PropertyMetadata(false));

        public static void Attach(DependencyObject root)
        {
            if (root == null) return;
            if (root is not UIElement element || (bool)root.GetValue(IsAttachedProperty)) return;
            root.SetValue(IsAttachedProperty, true);
            element.PreviewMouseMove += RootPreviewMouseMove;
            element.MouseLeave += RootPreviewMouseLeave;
            element.Dispatcher.BeginInvoke(new Action(() => UpdateAll(element, null)));
        }

        static void RootPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (sender is UIElement root) UpdateAll(root, e.GetPosition(root));
        }

        static void RootPreviewMouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is UIElement root) UpdateAll(root, null);
        }

        static void UpdateAll(UIElement root, Point? pointer)
        {
            UpdateNode(root, root, pointer);
        }

        static void UpdateNode(DependencyObject node, UIElement root, Point? pointer)
        {
            if (node is ScrollViewer viewer)
            {
                Point? position = null;
                if (pointer.HasValue)
                {
                    try { position = root.TranslatePoint(pointer.Value, viewer); }
                    catch { }
                }

                bool inside = position.HasValue
                    && position.Value.X >= 0 && position.Value.Y >= 0
                    && position.Value.X <= viewer.ActualWidth
                    && position.Value.Y <= viewer.ActualHeight;
                bool nearRight = inside && position.Value.X >= viewer.ActualWidth - 28;
                bool nearBottom = inside && position.Value.Y >= viewer.ActualHeight - 28;
                UpdateBars(viewer, nearRight, nearBottom);
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                UpdateNode(VisualTreeHelper.GetChild(node, i), root, pointer);
        }

        static void UpdateBars(ScrollViewer viewer, bool nearRight, bool nearBottom)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(viewer); i++)
                UpdateBars(VisualTreeHelper.GetChild(viewer, i), nearRight, nearBottom);
        }

        static void UpdateBars(DependencyObject node, bool nearRight, bool nearBottom)
        {
            if (node is ScrollBar bar)
                bar.Opacity = bar.Orientation == Orientation.Vertical
                    ? (nearRight ? 1 : 0)
                    : (nearBottom ? 1 : 0);

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                UpdateBars(VisualTreeHelper.GetChild(node, i), nearRight, nearBottom);
        }
    }
}