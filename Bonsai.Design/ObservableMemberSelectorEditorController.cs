using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Bonsai.Design
{
    sealed class ObservableMemberSelectorEditorController : MemberSelectorEditorController
    {
        readonly HashSet<TreeNode> pathNodes = new();

        public ObservableMemberSelectorEditorController(TreeView model, Type type)
            : base(model)
        {
            InitializeRoot(type);
        }

        protected override TreeNode CreateRoot(TreeNodeCollection nodes, string name, Type type)
        {
            var bindings = ExpressionHelper.GetGenericTypeBindings(typeof(IObservable<>), type);
            return bindings.Length == 1
                ? CreateNode(nodes, name, type, bindings[0])
                : EnsurePathNode(nodes, name, type, recurse: true);
        }

        internal override bool IsSelectable(TreeNode node)
        {
            return node != null && !pathNodes.Contains(node);
        }

        internal override TreeNode GetEmptySelection()
        {
            return IsSelectable(Root) ? Root : null;
        }

        TreeNode EnsurePathNode(TreeNodeCollection nodes, string name, Type type, bool recurse)
        {
            var node = EnsureNode(nodes, name, type, recurse);
            if (pathNodes.Add(node))
            {
                node.ForeColor = SystemColors.GrayText;
            }

            return node;
        }

        protected override void EnsureMemberNodes(TreeNodeCollection nodes, Type type, bool recurse)
        {
            var observables = ExpressionHelper.GetObservableMembers(type).ToList();
            var observableNames = new HashSet<string>(observables.Select(observable => observable.Name));
            type.VisitMember((member, memberType) =>
            {
                if (!observableNames.Contains(member.Name))
                {
                    EnsurePathNode(nodes, member.Name, memberType, recurse);
                }
            });

            foreach (var observable in observables)
            {
                if (nodes[observable.Name] == null)
                {
                    CreateNode(nodes, observable.Name, observable.ElementType);
                }
            }
        }
    }
}
