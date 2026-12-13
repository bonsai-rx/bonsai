using System.Collections.ObjectModel;
using System.Xml;
using System.Xml.Serialization;
using Bonsai.Editor.GraphModel;

namespace Bonsai.Editor.GraphView
{
    /// <summary>
    /// Represents the workflow nodes watched in the editor.
    /// </summary>
    public sealed class WorkflowWatchSettings
    {
        /// <summary>
        /// Gets the collection of watched workflow nodes.
        /// </summary>
        [XmlElement("Watch")]
        public Collection<WorkflowElementWatchSettings> WatchList { get; } = new();
    }

    /// <summary>
    /// Represents a workflow node watched in the editor.
    /// </summary>
    public sealed class WorkflowElementWatchSettings
    {
        [XmlIgnore]
        internal WorkflowEditorPath Path { get; set; }

        /// <summary>
        /// Gets or sets the path to the watched node in the workflow, as text.
        /// </summary>
        [XmlAttribute(nameof(Path))]
        public string PathXml
        {
            get => Path.ToString();
            set => Path = WorkflowEditorPath.Parse(value);
        }
    }
}
