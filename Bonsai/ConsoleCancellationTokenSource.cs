using System;
using System.Threading;

namespace Bonsai
{
    sealed class ConsoleCancellationTokenSource : CancellationTokenSource
    {
        public ConsoleCancellationTokenSource()
        {
            Console.CancelKeyPress += OnCancelKeyPress;
        }

        void OnCancelKeyPress(object sender, ConsoleCancelEventArgs e)
        {
            if (IsCancellationRequested)
                return;

            e.Cancel = true;
            Cancel();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Console.CancelKeyPress -= OnCancelKeyPress;
            base.Dispose(disposing);
        }
    }
}
