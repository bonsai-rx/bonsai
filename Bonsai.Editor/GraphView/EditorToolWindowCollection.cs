using System.Collections.ObjectModel;
using Bonsai.Editor.Docking;

namespace Bonsai.Editor.GraphView
{
    class EditorToolWindowCollection : KeyedCollection<string, EditorToolWindow>
    {
        protected override string GetKeyForItem(EditorToolWindow item)
        {
            return item.GetType().Name;
        }
    }
}
