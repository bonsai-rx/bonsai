using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Linq.Expressions;
using Bonsai.Expressions;

namespace Bonsai.Core.Tests
{
    [TestClass]
    public class ExpressionHelperTests
    {
        static readonly Expression PrimitiveConstant = Expression.Constant(string.Empty);
        static readonly Type PrimitiveAccessMemberType = typeof(int);
        const string PrimitiveAccess = "Length";

        [TestMethod]
        [ExpectedException(typeof(ArgumentNullException))]
        public void MemberAccess_NullInstance_ThrowsArgumentNullException()
        {
            ExpressionHelper.MemberAccess(null, string.Empty);
        }

        [TestMethod]
        public void MemberAccess_NullMemberPath_ReturnsInstance()
        {
            var result = ExpressionHelper.MemberAccess(PrimitiveConstant, null);
            Assert.AreSame(PrimitiveConstant, result);
        }

        [TestMethod]
        public void MemberAccess_EmptyMemberPath_ReturnsInstance()
        {
            var result = ExpressionHelper.MemberAccess(PrimitiveConstant, string.Empty);
            Assert.AreSame(PrimitiveConstant, result);
        }

        [TestMethod]
        public void MemberAccess_SelfMemberPath_ReturnsInstance()
        {
            var result = ExpressionHelper.MemberAccess(PrimitiveConstant, ExpressionHelper.ImplicitParameterName);
            Assert.AreSame(PrimitiveConstant, result);
        }

        [TestMethod]
        [ExpectedException(typeof(ArgumentException))]
        public void MemberAccess_DoubleSeparator_ThrowsArgumentException()
        {
            ExpressionHelper.MemberAccess(PrimitiveConstant, "..");
        }

        [TestMethod]
        [ExpectedException(typeof(ArgumentException))]
        public void MemberAccess_PrefixSeparator_ThrowsArgumentException()
        {
            ExpressionHelper.MemberAccess(PrimitiveConstant, "." + PrimitiveAccess);
        }

        [TestMethod]
        public void MemberAccess_ExistingMember_ReturnsMemberExpression()
        {
            var result = ExpressionHelper.MemberAccess(PrimitiveConstant, PrimitiveAccess);
            Assert.AreEqual(PrimitiveAccessMemberType, result.Type);
        }

        [TestMethod]
        [ExpectedException(typeof(ArgumentException))]
        public void MemberAccess_MethodName_ThrowsArgumentException()
        {
            ExpressionHelper.MemberAccess(PrimitiveConstant, "ToString");
        }

        [TestMethod]
        public void MemberAccess_HiddenPropertyInDerivedType_PreferDerivedProperty()
        {
            var derivedValue = Expression.Constant(new DerivedValueProperty());
            ExpressionHelper.MemberAccess(derivedValue, nameof(DerivedValueProperty.Value));
        }

        [TestMethod]
        public void MemberAccess_SameNameInternalFieldInDerivedType_PreferDerivedField()
        {
            var derivedValue = Expression.Constant(new DerivedNewProperty());
            ExpressionHelper.MemberAccess(derivedValue, nameof(DerivedNewProperty.InternalField));
        }

        public class SelectableMembers
        {
            public int Field;

            public int Value { get; set; }

            public int WriteOnly { set { } }

            public int this[int index] => index;

            [System.ComponentModel.Browsable(false)]
            public int Hidden { get; set; }

            [Obsolete]
            public int Old { get; set; }
        }

        [TestMethod]
        public void GetSelectableMembers_MixedMembers_ListsFieldsAndReadableProperties()
        {
            var members = ExpressionHelper.GetSelectableMembers(typeof(SelectableMembers));
            CollectionAssert.AreEqual(
                new[] { nameof(SelectableMembers.Field), nameof(SelectableMembers.Value) },
                members.Select(member => member.Name).ToArray());
        }

        public class CaseVariantMembers
        {
            public int value;

            public int Value { get; set; }
        }

        public class CaseVariantObservables
        {
            public IObservable<int> changed => System.Reactive.Linq.Observable.Return(0);

            public event Action<int> Changed;

            public void RaiseChanged(int value) => Changed?.Invoke(value);
        }

        [TestMethod]
        public void GetSelectableMembers_CaseVariantNames_ListsResolvedMemberOnce()
        {
            var members = ExpressionHelper.GetSelectableMembers(typeof(CaseVariantMembers)).ToArray();
            Assert.AreEqual(1, members.Length);
            Assert.AreEqual(typeof(CaseVariantMembers).GetProperty(nameof(CaseVariantMembers.Value)), members[0]);
        }

        [TestMethod]
        public void GetObservableMembers_CaseVariantEventName_ExcludesEvent()
        {
            var members = ExpressionHelper.GetObservableMembers(typeof(CaseVariantObservables)).ToArray();
            Assert.AreEqual(1, members.Length);
            Assert.AreEqual(nameof(CaseVariantObservables.changed), members[0].Name);
        }

        [TestMethod]
        public void GetSelectableMembers_HiddenDerivedProperty_ListsDerivedPropertyOnce()
        {
            var members = ExpressionHelper
                .GetSelectableMembers(typeof(DerivedValueProperty))
                .Where(member => member.Name == nameof(DerivedValueProperty.Value))
                .ToArray();
            Assert.AreEqual(1, members.Length);
            Assert.AreEqual(typeof(DerivedValueProperty), members[0].DeclaringType);
        }

        public interface IValueSource
        {
            IObservable<int> Values { get; }
        }

        public interface IDerivedValueSource : IValueSource
        {
        }

        static Type BuildObservableMemberElementType(Type sourceType, string selector)
        {
            var source = Expression.Parameter(typeof(IObservable<>).MakeGenericType(sourceType));
            var builder = new ObservableMember { Selector = selector };
            var result = builder.Build(new[] { source });
            return result.Type.GetGenericArguments()[0].GetGenericArguments()[0];
        }

        [TestMethod]
        public void GetObservableMembers_MemberEmitter_ListsObservableMembers()
        {
            var members = ExpressionHelper.GetObservableMembers(typeof(MemberEmitter)).ToArray();
            CollectionAssert.AreEqual(
                new[]
                {
                    nameof(MemberEmitter.Values),
                    nameof(MemberEmitter.Changed),
                    nameof(MemberEmitter.Logged),
                    nameof(MemberEmitter.Paired),
                    nameof(MemberEmitter.Counted)
                },
                members.Select(member => member.Name).ToArray());
            Assert.AreEqual(typeof(int), members[0].ElementType);
            Assert.AreEqual(typeof(Tuple<object, int>), members[1].ElementType);
        }

        [TestMethod]
        public void GetObservableMembers_EachMember_MatchesObservableMemberElementType()
        {
            foreach (var member in ExpressionHelper.GetObservableMembers(typeof(MemberEmitter)))
            {
                var elementType = BuildObservableMemberElementType(typeof(MemberEmitter), member.Name);
                Assert.AreEqual(member.ElementType, elementType, member.Name);
            }
        }

        [TestMethod]
        public void GetObservableMembers_NonBrowsableMember_ExcludedButStillBuilds()
        {
            var members = ExpressionHelper.GetObservableMembers(typeof(MemberEmitter));
            Assert.IsFalse(members.Any(member => member.Name == nameof(MemberEmitter.HiddenValues)));
            var elementType = BuildObservableMemberElementType(typeof(MemberEmitter), nameof(MemberEmitter.HiddenValues));
            Assert.AreEqual(typeof(int), elementType);
        }

        [TestMethod]
        public void GetObservableMembers_InheritedInterfaceProperty_ListedAndBuilds()
        {
            var members = ExpressionHelper.GetObservableMembers(typeof(IDerivedValueSource)).ToArray();
            Assert.AreEqual(1, members.Length);
            Assert.AreEqual(nameof(IValueSource.Values), members[0].Name);
            var elementType = BuildObservableMemberElementType(typeof(IDerivedValueSource), members[0].Name);
            Assert.AreEqual(typeof(int), elementType);
        }
    }
}
