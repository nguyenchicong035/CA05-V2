namespace SysInfoWpf.Services;

public readonly struct Box(double left, double top, double width, double height)
{
	public double Left { get; } = left;

	public double Top { get; } = top;

	public double Width { get; } = width;

	public double Height { get; } = height;

	public double Right => Left + Width;

	public double Bottom => Top + Height;

	public override string ToString()
	{
		return $"({Left:0.#},{Top:0.#} {Width:0.#}x{Height:0.#})";
	}
}
