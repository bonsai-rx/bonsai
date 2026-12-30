using System.Xml.Linq;
using Bonsai.Expressions;

namespace Bonsai
{
    class ExpressionElement(XElement element)
    {
        static readonly XName BuilderElementName = XName.Get(nameof(DisableBuilder.Builder), Constants.XmlNamespace);
        static readonly XName CombinatorElementName = XName.Get(nameof(CombinatorBuilder.Combinator), Constants.XmlNamespace);

        public XElement Xml { get; } = element;

        public bool IsDisabled
        {
            get { return IsXmlType(WorkflowMetadataReader.DisableTypeName); }
        }

        public XElement GetWorkflowElement()
        {
            var workflowElement = IsDisabled ? Xml.Element(BuilderElementName) : Xml;
            if (workflowElement != null && WorkflowMetadataReader.IsXmlType(workflowElement, Constants.XmlNamespace, WorkflowMetadataReader.CombinatorTypeName))
                workflowElement = workflowElement.Element(CombinatorElementName);
            return workflowElement;
        }

        public bool IsXmlType(string typeName)
        {
            return WorkflowMetadataReader.IsXmlType(Xml, Constants.XmlNamespace, typeName);
        }
    }
}
