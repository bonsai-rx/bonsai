using System;
using OpenCV.Net;
using System.ComponentModel;

namespace Bonsai.Vision
{
    /// <summary>
    /// Represents an operator that generates a sequence of images acquired from
    /// the specified camera.
    /// </summary>
    [DefaultProperty(nameof(Index))]
    [WorkflowElementIcon("Bonsai:ElementIcon.Video")]
    [Description("Generates a sequence of images acquired from the specified camera.")]
    public class CameraCapture : Source<IplImage>
    {
        readonly CapturePropertyCollection captureProperties = new CapturePropertyCollection();

        /// <summary>
        /// Gets or sets the index of the camera from which to acquire images.
        /// </summary>
        [Description("The index of the camera from which to acquire images.")]
        public int Index { get; set; }

        /// <summary>
        /// Gets the set of capture properties applied to the camera when this operator
        /// starts acquiring images.
        /// </summary>
        [Description("The set of capture properties applied to the camera when this operator starts acquiring images.")]
        public CapturePropertyCollection CaptureProperties
        {
            get { return captureProperties; }
        }

        /// <summary>
        /// Generates an observable sequence of images acquired from
        /// the camera with the specified index.
        /// </summary>
        /// <returns>
        /// A sequence of <see cref="IplImage"/> objects representing each frame
        /// acquired from the camera.
        /// </returns>
        public override IObservable<IplImage> Generate()
        {
            return CameraCaptureConnection.Acquire(Index, captureProperties);
        }
    }
}
