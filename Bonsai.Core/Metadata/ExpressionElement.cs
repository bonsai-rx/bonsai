using System.Xml.Linq;
using Bonsai.Expressions;

namespace Bonsai.Metadata
{
    class ExpressionElement(XElement element)
    {
        static readonly XName BuilderElementName = XName.Get(nameof(DisableBuilder.Builder), Constants.XmlNamespace);
        static readonly XName CombinatorElementName = XName.Get(nameof(CombinatorBuilder.Combinator), Constants.XmlNamespace);

        public XElement Xml => element;

        public bool IsDisabled => IsXmlType(Constants.DisableTypeName);

        public bool IsXmlType(string typeName) => Xml.IsXmlType(Constants.XmlNamespace, typeName);

        public XElement GetWorkflowElement()
        {
            var workflowElement = IsDisabled ? Xml.Element(BuilderElementName) : Xml;
            if (workflowElement?.IsXmlType(Constants.XmlNamespace, Constants.CombinatorTypeName) is true)
                workflowElement = workflowElement.Element(CombinatorElementName);
            return workflowElement;
        }
    }
}
