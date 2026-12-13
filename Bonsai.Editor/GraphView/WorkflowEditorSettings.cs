using System.Xml.Linq;
using System.Xml.Serialization;

namespace Bonsai.Editor.GraphView
{
    /// <summary>
    /// Represents the editor state of a workflow, as stored in its editor settings file.
    /// </summary>
    [XmlRoot("EditorSettings")]
    public sealed class WorkflowEditorSettings
    {
        /// <summary>
        /// Gets or sets the version of the editor that saved the settings.
        /// </summary>
        [XmlAttribute]
        public string Version { get; set; }

        /// <summary>
        /// Gets or sets the arrangement of the editor panels.
        /// </summary>
        [XmlAnyElement]
        public XElement DockPanel { get; set; }

        /// <summary>
        /// Gets or sets the workflow nodes watched in the editor.
        /// </summary>
        public WorkflowWatchSettings WatchSettings { get; set; }

        internal static XmlSerializer Serializer
        {
            get { return SerializerFactory.instance; }
        }

        #region SerializerFactory

        static class SerializerFactory
        {
            internal static readonly XmlSerializer instance = new(typeof(WorkflowEditorSettings));
        }

        #endregion
    }
}
