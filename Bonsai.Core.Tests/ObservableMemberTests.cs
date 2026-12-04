using System;
using System.Collections.Generic;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Bonsai.Expressions;
using Bonsai.Reactive;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Bonsai.Core.Tests
{
    [TestClass]
    public class ObservableMemberTests
    {
        [TestMethod]
        public void Build_EventHandlerEvent_AddsHandlerOnSubscription()
        {
            var emitter = new MemberEmitter();
            var sequences = new List<IObservable<Tuple<object, int>>>();
            using var subscription = new TestWorkflow()
                .AppendSource(Observable.Return(emitter).Concat(Observable.Never<MemberEmitter>()))
                .Append(new ObservableMember { Selector = nameof(MemberEmitter.Changed) })
                .AppendOutput()
                .BuildObservable<IObservable<Tuple<object, int>>>()
                .Subscribe(sequences.Add);
            Assert.AreEqual(1, sequences.Count);
            Assert.AreEqual(0, emitter.ChangedHandlerCount);

            var values = new List<int>();
            using (sequences[0].Subscribe(value => values.Add(value.Item2)))
            {
                Assert.AreEqual(1, emitter.ChangedHandlerCount);
                emitter.RaiseChanged(1);
            }

            Assert.AreEqual(0, emitter.ChangedHandlerCount);
            CollectionAssert.AreEqual(new[] { 1 }, values);
        }

        [TestMethod]
        public void Build_SwitchedEvent_RemovesPreviousElementHandler()
        {
            var first = new MemberEmitter();
            var second = new MemberEmitter();
            var source = new Subject<MemberEmitter>();
            var values = new List<int>();
            using var subscription = new TestWorkflow()
                .AppendSource(source)
                .Append(new ObservableMember { Selector = nameof(MemberEmitter.Changed) })
                .AppendCombinator(new Switch())
                .AppendOutput()
                .BuildObservable<Tuple<object, int>>()
                .Subscribe(value => values.Add(value.Item2));
            source.OnNext(first);
            first.RaiseChanged(1);
            source.OnNext(second);
            first.RaiseChanged(2);
            second.RaiseChanged(3);

            Assert.AreEqual(0, first.ChangedHandlerCount);
            Assert.AreEqual(1, second.ChangedHandlerCount);
            CollectionAssert.AreEqual(new[] { 1, 3 }, values);
        }

        [TestMethod]
        public void Build_EmptySelector_EmitsObservableElement()
        {
            var sequence = Observable.Range(0, 2);
            var sequences = new List<IObservable<int>>();
            using var subscription = new TestWorkflow()
                .AppendSource(Observable.Return(sequence))
                .Append(new ObservableMember())
                .AppendOutput()
                .BuildObservable<IObservable<int>>()
                .Subscribe(sequences.Add);
            Assert.AreEqual(1, sequences.Count);
            Assert.AreSame(sequence, sequences[0]);
        }

        [TestMethod]
        [ExpectedException(typeof(WorkflowBuildException))]
        public void Build_EmptySelectorNonObservableElement_ThrowsWorkflowBuildException()
        {
            new TestWorkflow()
                .AppendSource(Observable.Return(new MemberEmitter()))
                .Append(new ObservableMember())
                .AppendOutput()
                .Workflow
                .Build();
        }
    }
}
