namespace Bonsai
{
    static class Constants
    {
        public const string BonsaiExtension = ".bonsai";
        public const string XmlNamespace = "https://bonsai-rx.org/2018/workflow";
        public const string ReactiveXmlNamespace = "clr-namespace:Bonsai.Reactive;assembly=Bonsai.Core";
        public const string WorkflowBuilderElementName = nameof(WorkflowBuilder);
        public const string DescriptionElementName = nameof(WorkflowBuilder.Description);
        public const string WorkflowElementName = nameof(WorkflowBuilder.Workflow);
        public const string NodesElementName = "Nodes";
        public const string ExpressionElementName = "Expression";
        public const string EdgesElementName = "Edges";
        public const string EdgeElementName = "Edge";
        public const string PropertyElementName = "Property";
        public const string DisableTypeName = "Disable";
        public const string CombinatorTypeName = "Combinator";
        public const string ExternalizedMappingTypeName = "ExternalizedMapping";
        public const string WorkflowInputTypeName = "WorkflowInput";
        public const string IncludeWorkflowTypeName = "IncludeWorkflow";
        public const string TypeArgumentsAttributeName = "TypeArguments";
    }
}
