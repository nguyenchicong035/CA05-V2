using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class Backdrop
{
	private sealed class Token : IDisposable
	{
		private Action _a;

		public Token(Action a)
		{
			_a = a;
		}

		public void Dispose()
		{
			Action a = _a;
			_a = null;
			a?.Invoke();
		}
	}

	private sealed class DimAdorner : Adorner
	{
		private static readonly Brush Fill = MakeFill();

		private static Brush MakeFill()
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(114.75), 0, 0, 0));
			solidColorBrush.Freeze();
			return solidColorBrush;
		}

		public DimAdorner(UIElement e)
			: base(e)
		{
			IsHitTestVisible = true;
		}

		protected override void OnRender(DrawingContext dc)
		{
			dc.DrawRectangle(Fill, null, new Rect(AdornedElement.RenderSize));
		}
	}

	public const double DimOpacity = 0.45;

	public const double BlurRadius = 8.0;

	public static void AttachTo(Window dialog)
	{
		if (dialog == null)
		{
			return;
		}
		IDisposable token = null;
		dialog.Loaded += (object s, RoutedEventArgs e) =>
		{
			try
			{
				token = Show(dialog.Owner);
			}
			catch (Exception ex)
			{
				Diag.Silent("Backdrop.Show", ex);
			}
		};
		dialog.Closed += (object? s, EventArgs e) =>
		{
			try
			{
				token?.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("Backdrop.Hide", ex);
			}
			token = null;
		};
	}

	public static IDisposable Show(Window owner, bool blur = true)
	{
		if (owner != null)
		{
			object content = owner.Content;
			UIElement root = content as UIElement;
			if (root != null)
			{
				AdornerLayer layer = AdornerLayer.GetAdornerLayer(root);
				if (layer == null)
				{
					return null;
				}
				DimAdorner dim = new DimAdorner(root);
				layer.Add(dim);
				Effect previous = root.Effect;
				bool blurred = false;
				if (blur && previous == null)
				{
					root.Effect = new BlurEffect
					{
						Radius = 8.0,
						RenderingBias = RenderingBias.Performance,
						KernelType = KernelType.Gaussian
					};
					blurred = true;
				}
				return new Token(() =>
				{
					layer.Remove(dim);
					if (blurred && root.Effect is BlurEffect)
					{
						root.Effect = previous;
					}
				});
			}
		}
		return null;
	}
}
