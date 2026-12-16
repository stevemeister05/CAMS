using System.Drawing;

namespace CAMS.Winforms.Fingerprint;

/// <summary>
/// A live sensor frame borrowed for the duration of the preview callback.
/// </summary>
public sealed class FingerprintPreviewEventArgs : EventArgs
{
	/// <summary>
	/// Gets the scanner image. It is valid only during the synchronous callback.
	/// Consumers must clone it to retain it and must not dispose or modify this image.
	/// The enroller disposes it when the callback returns.
	/// </summary>
	public Bitmap Image { get; }


	public FingerprintPreviewEventArgs(Bitmap image)
	{
		ArgumentNullException.ThrowIfNull(image);
		Image = image;
	}
}
