using System;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Bonsai.Dag;
using Bonsai.Expressions;

namespace Bonsai
{
    class ExpressionElementGraph : DirectedGraph<ExpressionElement, ExpressionBuilderArgument>
    {
        static readonly XNamespace DescriptorNamespace = Constants.XmlNamespace;
        static readonly XName NodesElementName = DescriptorNamespace + WorkflowMetadataReader.NodesElementName;
        static readonly XName ExpressionElementName = DescriptorNamespace + WorkflowMetadataReader.ExpressionElementName;
        static readonly XName EdgesElementName = DescriptorNamespace + nameof(ExpressionBuilderGraphDescriptor.Edges);
        static readonly XName EdgeElementName = DescriptorNamespace + WorkflowMetadataReader.EdgeElementName;

        public ExpressionElementGraph(XElement workflow)
        {
            var nodes = workflow.Element(NodesElementName)?
                .Elements(ExpressionElementName)
                .Select(element => Add(new ExpressionElement(element)))
                .ToArray() ?? Array.Empty<Node<ExpressionElement, ExpressionBuilderArgument>>();
            var edges = workflow.Element(EdgesElementName)?
                .Elements(EdgeElementName) ?? Enumerable.Empty<XElement>();
            foreach (var edge in edges)
            {
                var from = XmlConvert.ToInt32((string)edge.Attribute(nameof(ExpressionBuilderArgumentDescriptor.From)));
                var to = XmlConvert.ToInt32((string)edge.Attribute(nameof(ExpressionBuilderArgumentDescriptor.To)));
                var label = new ExpressionBuilderArgument((string)edge.Attribute(nameof(ExpressionBuilderArgumentDescriptor.Label)));
                AddEdge(nodes[from], nodes[to], label);
            }
        }
    }
}
