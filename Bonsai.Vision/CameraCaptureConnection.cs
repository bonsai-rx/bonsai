using System;
using System.Collections.Concurrent;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading.Tasks;
using OpenCV.Net;

namespace Bonsai.Vision
{
    class CameraCaptureConnection
    {
        static readonly ConcurrentDictionary<int, CameraCaptureConnection> connections = new();
        readonly object captureLock = new();
        readonly BehaviorSubject<Capture> activeCapture = new(null);
        readonly IObservable<IplImage> source;

        private CameraCaptureConnection(int index)
        {
            source = Observable.Create<IplImage>((observer, cancellationToken) =>
            {
                return Task.Factory.StartNew(() =>
                {
                    lock (captureLock)
                    {
                        using (var capture = Capture.CreateCameraCapture(index))
                        {
                            try
                            {
                                activeCapture.OnNext(capture);
                                while (!cancellationToken.IsCancellationRequested)
                                {
                                    var image = capture.QueryFrame();
                                    if (image == null)
                                    {
                                        observer.OnError(new InvalidOperationException("Unable to acquire camera frame."));
                                        break;
                                    }
                                    else observer.OnNext(image.Clone());
                                }
                            }
                            finally { activeCapture.OnNext(null); }
                        }
                    }
                },
                cancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
            })
            .PublishReconnectable()
            .RefCount();
        }

        public static IObservable<IplImage> Acquire(int index, CapturePropertyCollection properties)
        {
            var connection = connections.GetOrAdd(index, index => new CameraCaptureConnection(index));
            return connection.Acquire(properties);
        }

        IObservable<IplImage> Acquire(CapturePropertyCollection properties)
        {
            return Observable.Create<IplImage>(observer =>
            {
                var captureSubscription = activeCapture.Subscribe(capture =>
                {
                    if (capture != null)
                    {
                        foreach (var setting in properties)
                        {
                            capture.SetProperty(setting.Property, setting.Value);
                        }
                    }

                    properties.Capture = capture;
                });

                var frameSubscription = source.Subscribe(observer);
                return Disposable.Create(() =>
                {
                    frameSubscription.Dispose();
                    captureSubscription.Dispose();
                    properties.Capture = null;
                });
            });
        }
    }
}
