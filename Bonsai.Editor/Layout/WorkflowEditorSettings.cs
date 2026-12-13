using System;

namespace Bonsai.Editor.Layout
{
    /// <summary>
    /// Represents the settings of a nested workflow editor window, stored in the legacy layout format.
    /// </summary>
    [Obsolete]
    public class WorkflowEditorSettings : VisualizerWindowSettings
    {
        /// <summary>
        /// Gets or sets the settings of the nested workflow editor window.
        /// </summary>
        public VisualizerWindowSettings EditorDialogSettings { get; set; }

        /// <summary>
        /// Gets or sets the layout of the visualizer windows inside the nested workflow.
        /// </summary>
        public VisualizerLayout EditorVisualizerLayout { get; set; }
    }
}
