using System;
using System.ComponentModel;
using System.Reactive.Linq;

namespace Bonsai.Core.Tests
{
    public class MemberEmitter
    {
        public IObservable<int> Values => Observable.Range(0, 3);

        [Browsable(false)]
        public IObservable<int> HiddenValues => Values;

        public event EventHandler<int> Changed;

        public event Action<string> Logged;

        public event Action<int, string> Paired;

        public event Action<int, int, int, int, int, int, int, int, int> Counted;

        public event RefValueHandler Adjusted;

        public int ChangedHandlerCount => Changed?.GetInvocationList().Length ?? 0;

        public void RaiseChanged(int value) => Changed?.Invoke(this, value);

        public void RaiseLogged(string value) => Logged?.Invoke(value);

        public void RaisePaired(int value, string name) => Paired?.Invoke(value, name);

        public void RaiseCounted() => Counted?.Invoke(1, 2, 3, 4, 5, 6, 7, 8, 9);
    }
}
