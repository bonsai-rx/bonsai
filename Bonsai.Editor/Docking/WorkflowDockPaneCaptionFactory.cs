using WeifenLuo.WinFormsUI.Docking;

namespace Bonsai.Editor.Docking
{
    class WorkflowDockPaneCaptionFactory : DockPanelExtender.IDockPaneCaptionFactory
    {
        public DockPaneCaptionBase CreateDockPaneCaption(DockPane pane)
        {
            return new WorkflowDockPaneCaption(pane);
        }
    }
}
