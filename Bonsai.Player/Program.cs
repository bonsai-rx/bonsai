using System.Xml;
using Bonsai.Expressions;
using System.Reactive.Linq;
using Bonsai.Configuration;
using System.Threading.Tasks;
using System.CommandLine;
using System.IO;
using System.Linq;

namespace Bonsai.Player
{
    class Program
    {
        static async Task<int> Main(string[] args)
        {
            var filePath = new Argument<FileInfo>("WORKFLOW")
            {
                Description = "The workflow file to run.",
                CustomParser = result =>
                {
                    var filePath = result.Tokens.Single().Value;
                    if (!File.Exists(filePath))
                    {
                        result.AddError("The specified workflow file path does not exist.");
                        return null;
                    }
                    else return new FileInfo(filePath);
                }
            };
            var rootCommand = new RootCommand("Run Bonsai workflows from the command-line.");
            rootCommand.Add(filePath);
            rootCommand.SetAction(async parseResult =>
            {
                WorkflowBuilder workflowBuilder;
                ConfigurationHelper.SetAssemblyResolve();
                using (var reader = XmlReader.Create(parseResult.GetValue(filePath).FullName))
                {
                    workflowBuilder = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader);
                }

                await workflowBuilder.Workflow.BuildObservable();
            });
            return await rootCommand.Parse(args).InvokeAsync();
        }
    }
}
