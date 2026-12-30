using System.Xml.Linq;
using Bonsai.Expressions;

namespace Bonsai
{
    class ExpressionElement(XElement element)
    {
        static readonly XNamespace DescriptorNamespace = Constants.XmlNamespace;
        static readonly XName BuilderElementName = DescriptorNamespace + nameof(DisableBuilder.Builder);
        static readonly XName CombinatorElementName = DescriptorNamespace + nameof(CombinatorBuilder.Combinator);

        public XElement Xml { get; } = element;

        public bool IsDisabled
        {
            get { return IsXmlType(WorkflowMetadataReader.DisableTypeName); }
        }

        public XElement GetWorkflowElement()
        {
            var workflowElement = Xml;
            if (IsXmlType(workflowElement, WorkflowMetadataReader.DisableTypeName))
                workflowElement = workflowElement.Element(BuilderElementName);
            if (workflowElement != null && IsXmlType(workflowElement, WorkflowMetadataReader.CombinatorTypeName))
                workflowElement = workflowElement.Element(CombinatorElementName);
            return workflowElement;
        }

        public bool IsXmlType(string typeName)
        {
            return IsXmlType(Xml, typeName);
        }

        static bool IsXmlType(XElement element, string typeName)
        {
            return WorkflowMetadataReader.IsXmlType(element, Constants.XmlNamespace, typeName);
        }
    }
}
