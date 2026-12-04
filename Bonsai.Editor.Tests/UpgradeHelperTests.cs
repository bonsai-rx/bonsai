using System.Linq;
using Bonsai.Core.Tests;
using Bonsai.Editor.GraphModel;
using Bonsai.Expressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Bonsai.Editor.Tests
{
    [TestClass]
    public class UpgradeHelperTests
    {
#pragma warning disable CS0612 // Type or member is obsolete
        static ExpressionBuilderGraph CreateMemberSelectorWorkflow(string selector, TypeMapping typeMapping = null)
        {
            return new TestWorkflow()
                .AppendValue(0)
                .Append(new MemberSelectorBuilder { Selector = selector, TypeMapping = typeMapping })
                .AppendNested(input => input
                    .Append(new MemberSelectorBuilder { Selector = selector })
                    .AppendOutput(),
                    workflow => new GroupWorkflowBuilder(workflow))
                .Workflow;
        }
#pragma warning restore CS0612 // Type or member is obsolete

        static SelectMember[] GetSelectors(ExpressionBuilderGraph workflow)
        {
            return workflow.Descendants().OfType<SelectMember>().ToArray();
        }

        [TestMethod]
        public void TryUpgradeWorkflow_MemberSelector_ReplacedWithSelectMember()
        {
            var typeMapping = new TypeMapping<int>();
            var workflow = CreateMemberSelectorWorkflow("Item1", typeMapping);
            var upgraded = UpgradeHelper.TryUpgradeWorkflow(workflow, SemanticVersion.Parse("2.9.0"), out var upgradedWorkflow);

            Assert.IsTrue(upgraded);
            var selectors = GetSelectors(upgradedWorkflow);
            Assert.AreEqual(2, selectors.Length);
            Assert.IsTrue(selectors.All(selector => selector.GetType() == typeof(SelectMember) && selector.Selector == "Item1"));
            Assert.AreSame(typeMapping, selectors[0].TypeMapping);
        }

        [TestMethod]
        public void TryUpgradeWorkflow_LegacyPrefixMemberSelector_ReplacedWithUnprefixedSelectMember()
        {
            var workflow = CreateMemberSelectorWorkflow(ExpressionBuilderArgument.ArgumentNamePrefix + ".Item1");
            var upgraded = UpgradeHelper.TryUpgradeWorkflow(workflow, SemanticVersion.Parse("2.3.0"), out var upgradedWorkflow);

            Assert.IsTrue(upgraded);
            var selectors = GetSelectors(upgradedWorkflow);
            Assert.AreEqual(2, selectors.Length);
            Assert.IsTrue(selectors.All(selector => selector.GetType() == typeof(SelectMember) && selector.Selector == "Item1"));
        }

        [TestMethod]
        public void TryUpgradeWorkflow_DeprecationTargetVersion_WorkflowUnchanged()
        {
            var workflow = CreateMemberSelectorWorkflow("Item1");
            var upgraded = UpgradeHelper.TryUpgradeWorkflow(workflow, SemanticVersion.Parse("2.10.0"), out var upgradedWorkflow);

            Assert.IsFalse(upgraded);
            Assert.AreSame(workflow, upgradedWorkflow);
        }
    }
}
