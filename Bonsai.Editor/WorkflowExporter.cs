using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Bonsai.Editor.GraphView;
using Bonsai.Editor.Properties;
using Bonsai.Expressions;

namespace Bonsai.Editor
{
    internal static class WorkflowExporter
    {
        public static void ExportImage(string fileName, string imageFileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (!File.Exists(fileName))
            {
                throw new FileNotFoundException(string.Format(Resources.OpenWorkflow_FileNotFound, fileName), fileName);
            }

            if (string.IsNullOrEmpty(imageFileName))
            {
                throw new ArgumentException("No output image file is specified.", nameof(imageFileName));
            }

            var workflowBuilder = WorkflowBuilder.Load(fileName);
            if (workflowBuilder.Workflow.Descendants().Any(builder =>
                    ExpressionBuilder.GetWorkflowElement(builder) is UnknownTypeBuilder))
            {
                throw new InvalidOperationException(Resources.ExportWorkflowWithUnknownTypes_Error);
            }

            var iconRenderer = new SvgRendererFactory();
            var extension = Path.GetExtension(imageFileName);
            if (extension == ".svg")
            {
                var svg = ExportHelper.ExportSvg(workflowBuilder.Workflow, iconRenderer);
                File.WriteAllText(imageFileName, svg);
            }
            else
            {
                using var bitmap = ExportHelper.ExportBitmap(workflowBuilder.Workflow, Control.DefaultFont, iconRenderer);
                bitmap.Save(imageFileName);
            }
        }
    }
}
