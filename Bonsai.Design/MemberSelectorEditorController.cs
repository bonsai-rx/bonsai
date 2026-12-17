using Microsoft.CSharp;
using System;
using System.CodeDom;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Bonsai.Design
{
    class MemberSelectorEditorController : IDisposable
    {
        TreeNode root;
        readonly TreeView treeView;
        CSharpCodeProvider provider;
        const string IndexBegin = "[";
        const string RootLabel = "Source";

        public MemberSelectorEditorController(TreeView model, Type type)
            : this(model)
        {
            InitializeRoot(type);
        }

        protected MemberSelectorEditorController(TreeView model)
        {
            treeView = model;
            provider = new CSharpCodeProvider();
            treeView.BeforeExpand += treeView_BeforeExpand;
        }

        internal TreeNode Root => root;

        protected void InitializeRoot(Type type)
        {
            root = CreateRoot(treeView.Nodes, RootLabel, type);
        }

        protected virtual TreeNode CreateRoot(TreeNodeCollection nodes, string name, Type type)
        {
            return EnsureNode(nodes, name, type);
        }

        internal virtual bool IsSelectable(TreeNode node)
        {
            return true;
        }

        internal virtual TreeNode GetEmptySelection()
        {
            return null;
        }

        internal void InitializeSelection(IEnumerable<string> memberChain)
        {
            var nodes = root.Nodes;
            foreach (var memberName in memberChain)
            {
                var nodeName = memberName;
                var indexBegin = nodeName.IndexOf(IndexBegin);
                if (indexBegin >= 0) nodeName = nodeName.Substring(0, indexBegin);
                var node = nodes[nodeName];
                if (node == null)
                {
                    treeView.SelectedNode = node;
                    break;
                }

                ExpandNode(node);
                nodes = node.Nodes;
                treeView.SelectedNode = node;
            }
        }

        void ExpandNode(TreeNode node)
        {
            if (node.Nodes.Count > 0)
            {
                InitializeMemberTree(node.Nodes, (Type)node.Tag);
            }
        }

        protected TreeNode CreateNode(TreeNodeCollection nodes, string name, Type type, Type labelType = null)
        {
            var typeRef = new CodeTypeReference(labelType ?? type);
            var node = nodes.Add(name, name + string.Format(" ({0})", provider.GetTypeOutput(typeRef)));
            node.Tag = type;
            return node;
        }

        internal TreeNode EnsureNode(TreeNodeCollection nodes, string name, Type type, bool recurse = true)
        {
            var node = nodes[name];
            if (node == null)
            {
                node = CreateNode(nodes, name, type);
            }

            if (node.Nodes.Count == 0 && recurse)
            {
                EnsureMemberNodes(node.Nodes, type, recurse: false);
            }

            return node;
        }

        protected virtual void EnsureMemberNodes(TreeNodeCollection nodes, Type type, bool recurse)
        {
            type.VisitMember((member, memberType) => EnsureNode(nodes, member.Name, memberType, recurse));
        }

        internal void InitializeMemberTree(TreeNodeCollection nodes, Type componentType)
        {
            if (componentType == null)
            {
                throw new ArgumentNullException(nameof(componentType));
            }

            EnsureMemberNodes(nodes, componentType, recurse: true);
        }

        private void treeView_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            treeView.SuspendLayout();
            ExpandNode(e.Node);
            treeView.ResumeLayout();
        }

        internal string GetSelectedMember()
        {
            var memberChain = GetSelectedMembers().Reverse();
            return string.Join(ExpressionHelper.MemberSeparator, memberChain.ToArray());
        }

        IEnumerable<string> GetSelectedMembers()
        {
            var node = treeView.SelectedNode;
            while (node != null && node != root)
            {
                yield return node.Name;
                node = node.Parent;
            }
        }

        public void Dispose()
        {
            if (provider != null)
            {
                provider.Dispose();
                provider = null;
            }
        }
    }
}
