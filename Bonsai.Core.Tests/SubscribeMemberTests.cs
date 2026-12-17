using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Bonsai.Expressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Bonsai.Core.Tests
{
    [TestClass]
    public class SubscribeMemberTests
    {
        static IObservable<TResult> BuildSubscription<TSource, TResult>(IObservable<TSource> source, string selector)
        {
            return new TestWorkflow()
                .AppendSource(source)
                .Append(new SubscribeMember { Selector = selector })
                .AppendOutput()
                .BuildObservable<TResult>();
        }

        [TestMethod]
        public async Task Build_ObservableProperty_MergesAllElementSequences()
        {
            var source = new[] { new MemberEmitter(), new MemberEmitter() }.ToObservable();
            var values = await BuildSubscription<MemberEmitter, int>(source, nameof(MemberEmitter.Values)).ToArray();
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 0, 1, 2 }, values);
        }

        [TestMethod]
        public void Build_EventHandlerEvent_EmitsSenderAndArgumentsUntilDisposal()
        {
            var emitter = new MemberEmitter();
            var values = new List<Tuple<object, int>>();
            var subscription = BuildSubscription<MemberEmitter, Tuple<object, int>>(
                Observable.Return(emitter).Concat(Observable.Never<MemberEmitter>()),
                nameof(MemberEmitter.Changed))
                .Subscribe(values.Add);
            emitter.RaiseChanged(1);
            emitter.RaiseChanged(2);
            Assert.AreEqual(1, emitter.ChangedHandlerCount);

            subscription.Dispose();
            emitter.RaiseChanged(3);
            CollectionAssert.AreEqual(new[] { 1, 2 }, values.Select(value => value.Item2).ToArray());
            Assert.IsTrue(values.All(value => value.Item1 == emitter));
            Assert.AreEqual(0, emitter.ChangedHandlerCount);
        }

        [TestMethod]
        public void Build_MultipleArgumentEvent_EmitsArgumentTuple()
        {
            var emitter = new MemberEmitter();
            var values = new List<Tuple<int, string>>();
            using var subscription = BuildSubscription<MemberEmitter, Tuple<int, string>>(
                Observable.Return(emitter).Concat(Observable.Never<MemberEmitter>()),
                nameof(MemberEmitter.Paired))
                .Subscribe(values.Add);
            emitter.RaisePaired(1, "first");
            CollectionAssert.AreEqual(new[] { Tuple.Create(1, "first") }, values);
        }

        [TestMethod]
        public void Build_NineArgumentEvent_EmitsNestedArgumentTuple()
        {
            var emitter = new MemberEmitter();
            var values = new List<Tuple<int, int, int, int, int, int, int, Tuple<int, int>>>();
            using var subscription = BuildSubscription<MemberEmitter, Tuple<int, int, int, int, int, int, int, Tuple<int, int>>>(
                Observable.Return(emitter).Concat(Observable.Never<MemberEmitter>()),
                nameof(MemberEmitter.Counted))
                .Subscribe(values.Add);
            emitter.RaiseCounted();
            Assert.AreEqual(1, values.Count);
            var expected = new Tuple<int, int, int, int, int, int, int, Tuple<int, int>>(1, 2, 3, 4, 5, 6, 7, Tuple.Create(8, 9));
            Assert.AreEqual(expected, values[0]);
        }

        [TestMethod]
        public void Build_ActionEvent_EmitsArgument()
        {
            var emitter = new MemberEmitter();
            var values = new List<string>();
            using var subscription = BuildSubscription<MemberEmitter, string>(
                Observable.Return(emitter).Concat(Observable.Never<MemberEmitter>()),
                nameof(MemberEmitter.Logged))
                .Subscribe(values.Add);
            emitter.RaiseLogged("value");
            CollectionAssert.AreEqual(new[] { "value" }, values);
        }

        [TestMethod]
        public async Task Build_EmptySelector_MergesNestedSequences()
        {
            var source = new[] { Observable.Range(0, 2), Observable.Range(5, 2) }.ToObservable();
            var values = await BuildSubscription<IObservable<int>, int>(source, null).ToArray();
            CollectionAssert.AreEquivalent(new[] { 0, 1, 5, 6 }, values);
        }

        [TestMethod]
        public void Build_RefParameterEvent_ThrowsUnsupportedHandlerError()
        {
            var workflow = new TestWorkflow()
                .AppendSource(Observable.Return(new MemberEmitter()))
                .Append(new SubscribeMember { Selector = nameof(MemberEmitter.Adjusted) })
                .AppendOutput()
                .Workflow;
            var error = Assert.ThrowsException<WorkflowBuildException>(() => workflow.Build());
            Assert.IsInstanceOfType(error.InnerException, typeof(InvalidOperationException));
            StringAssert.Contains(error.InnerException.Message, "is not supported");
        }

        [TestMethod]
        [ExpectedException(typeof(WorkflowBuildException))]
        public void Build_NonObservableMember_ThrowsWorkflowBuildException()
        {
            new TestWorkflow()
                .AppendSource(Observable.Return(new MemberEmitter()))
                .Append(new SubscribeMember { Selector = nameof(MemberEmitter.ChangedHandlerCount) })
                .AppendOutput()
                .Workflow
                .Build();
        }
    }
}
