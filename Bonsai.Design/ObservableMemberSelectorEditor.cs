using System;

namespace Bonsai.Design
{
    class ObservableMemberSelectorEditor : MemberSelectorEditor
    {
        internal override IMemberSelectorEditorDialog CreateEditorDialog(Type expressionType)
        {
            return new MemberSelectorEditorDialog(treeView => new ObservableMemberSelectorEditorController(treeView, expressionType));
        }
    }
}
