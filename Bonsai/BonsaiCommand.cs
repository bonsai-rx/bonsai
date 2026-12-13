using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using System.Globalization;
using System.IO;
using Bonsai.Configuration;

namespace Bonsai
{
    sealed class BonsaiCommand : RootCommand
    {
        internal const string PackageManagerUpdates = "updates";
        static readonly ParserConfiguration ParserConfiguration = new()
        {
            EnablePosixBundling = false,
            ResponseFileTokenReplacer = null
        };

        readonly List<Func<ParseResult, IEnumerable<string>>> forwardedOptions = new();

        public BonsaiCommand()
            : base("The compiler, package manager, and IDE for the Bonsai visual reactive programming language.")
        {
            Workflow = new Argument<FileSystemInfo>("workflow")
            {
                Description = "The workflow file to open, or a folder to use as the working directory.",
                Arity = ArgumentArity.ZeroOrOne
            };
            Workflow.Validators.Add(ValidateWorkflow);

            Start = new Option<bool>("--start", "-s")
            {
                Description = "Start the workflow when the editor opens.",
                Arity = ArgumentArity.Zero
            };

            StartWithoutDebugging = new Option<bool>("--start-no-debug", "-snd", "--startnodebug")
            {
                Description = "Start the workflow without debugging when the editor opens.",
                Arity = ArgumentArity.Zero
            };

            Debug = new Option<bool>("--debug", "-d")
            {
                Description = "Run the workflow with debugging.",
                Arity = ArgumentArity.Zero
            };

            PropertyAssignments = new Option<Dictionary<string, string>>("--property", "-p")
            {
                Description = "Assign a value to a workflow property.",
                HelpName = "name=value",
                Arity = ArgumentArity.OneOrMore,
                CustomParser = ParsePropertyAssignments
            };

            LibraryFolders = Forwarded(new Option<DirectoryInfo[]>("--lib", "-l")
            {
                Description = "Add a folder to the assembly search path.",
                HelpName = "folder",
                Arity = ArgumentArity.OneOrMore
            });

            EditorScale = Forwarded(new Option<float>("--editor-scale", "-es", "--editorscale")
            {
                Description = "The scale factor for the editor user interface.",
                HelpName = "scale",
                DefaultValueFactory = _ => 1f,
                CustomParser = ParseScale
            });

            DebugScripts = new Option<bool>("--debug-scripts", "-ds", "--debugscripts")
            {
                Description = "Compile the extension scripts with debug symbols.",
                Arity = ArgumentArity.Zero
            };

            SuppressEditor = Forwarded(new Option<bool>("--no-editor", "-ne", "--noeditor")
            {
                Description = "Run the workflow without the editor.",
                Arity = ArgumentArity.Zero
            });

            VisualizerLayout = Forwarded(new Option<FileInfo>("--visualizer-layout", "-vl", "--visualizerlayout")
            {
                Description = "The visualizer layout file to use when running without the editor.",
                HelpName = "file"
            });

            Check = Forwarded(new Option<bool>("--check", "-c")
            {
                Description = "Check that the workflow builds, without running it.",
                Arity = ArgumentArity.Zero
            });

            ExportImage = Forwarded(new Option<FileInfo>("--export-image", "-ei", "--exportimage")
            {
                Description = "Export an image of the workflow to the specified file.",
                HelpName = "file"
            });

            ExportPackage = new Option<bool>("--export-package", "-ep", "--exportpackage")
            {
                Description = "Export the workflow as a package.",
                Arity = ArgumentArity.Zero
            };

            PackageManager = new Option<string>("--package-manager", "-pm", "--packagemanager")
            {
                Description = "Open the package manager, on the updates tab if updates is specified.",
                HelpName = PackageManagerUpdates,
                Arity = ArgumentArity.ZeroOrOne
            };
            PackageManager.AcceptOnlyFromAmong(PackageManagerUpdates);

            Gallery = new Option<bool>("--gallery", "-g")
            {
                Description = "Open the workflow gallery.",
                Arity = ArgumentArity.Zero
            };

            InitializeEnvironment = new Option<bool>("--init", "-i")
            {
                Description = "Create a local environment in the current folder.",
                Arity = ArgumentArity.Zero
            };

            DisplayEnvironmentInfo = new Option<bool>("--info")
            {
                Description = "Display the path, version, and checksum of the local environment.",
                Arity = ArgumentArity.Zero
            };

            SuppressEnvironment = new Option<bool>("--no-env", "--noenv")
            {
                Description = "Run this installation instead of the local environment.",
                Arity = ArgumentArity.Zero
            };

            SuppressBootstrap = new Option<bool>("--no-boot", "-nb", "--noboot")
            {
                Description = "Run without restoring the environment packages.",
                Arity = ArgumentArity.Zero
            };

            ReloadEditor = new Option<bool>("--reload-editor")
            {
                Hidden = true,
                Arity = ArgumentArity.Zero
            };

            Pipe = new Option<string>("--@pipe")
            {
                Hidden = true
            };

            Add(Workflow);
            Add(Start);
            Add(StartWithoutDebugging);
            Add(Debug);
            Add(PropertyAssignments);
            Add(LibraryFolders);
            Add(EditorScale);
            Add(DebugScripts);
            Add(SuppressEditor);
            Add(VisualizerLayout);
            Add(Check);
            Add(ExportImage);
            Add(ExportPackage);
            Add(PackageManager);
            Add(Gallery);
            Add(InitializeEnvironment);
            Add(DisplayEnvironmentInfo);
            Add(SuppressEnvironment);
            Add(SuppressBootstrap);
            Add(ReloadEditor);
            Add(Pipe);
            Validators.Add(ValidateWorkflowActions);
        }

        public Argument<FileSystemInfo> Workflow { get; }

        public Option<bool> Start { get; }

        public Option<bool> StartWithoutDebugging { get; }

        public Option<bool> Debug { get; }

        public Option<Dictionary<string, string>> PropertyAssignments { get; }

        public Option<DirectoryInfo[]> LibraryFolders { get; }

        public Option<float> EditorScale { get; }

        public Option<bool> DebugScripts { get; }

        public Option<bool> SuppressEditor { get; }

        public Option<FileInfo> VisualizerLayout { get; }

        public Option<bool> Check { get; }

        public Option<FileInfo> ExportImage { get; }

        public Option<bool> ExportPackage { get; }

        public Option<string> PackageManager { get; }

        public Option<bool> Gallery { get; }

        public Option<bool> InitializeEnvironment { get; }

        public Option<bool> DisplayEnvironmentInfo { get; }

        public Option<bool> SuppressEnvironment { get; }

        public Option<bool> SuppressBootstrap { get; }

        public Option<bool> ReloadEditor { get; }

        public Option<string> Pipe { get; }

        public ParseResult Parse(string[] args)
        {
            var parseResult = Parse(args, ParserConfiguration);
            if (parseResult.Action is ParseErrorAction errorAction)
                errorAction.ShowHelp = false;
            return parseResult;
        }

        public bool TargetsLocalEnvironment(ParseResult parseResult)
        {
            return !parseResult.GetValue(SuppressEnvironment) &&
                parseResult.GetValue(Pipe) is null &&
                !parseResult.GetValue(InitializeEnvironment) &&
                !parseResult.GetValue(DisplayEnvironmentInfo);
        }

        public IEnumerable<string> GetForwardedArguments(ParseResult parseResult)
        {
            foreach (var getArguments in forwardedOptions)
            {
                foreach (var argument in getArguments(parseResult))
                    yield return argument;
            }
        }

        Option<T> Forwarded<T>(Option<T> option)
        {
            forwardedOptions.Add(parseResult => GetForwardedArguments(option, parseResult));
            return option;
        }

        static IEnumerable<string> GetForwardedArguments<T>(Option<T> option, ParseResult parseResult)
        {
            var result = parseResult.GetResult(option);
            if (result is null || result.Implicit)
                yield break;

            if (option.Arity.MaximumNumberOfValues == 0)
            {
                yield return option.Name;
                yield break;
            }

            var value = parseResult.GetValue(option);
            var values = value is IEnumerable<object> items ? items : new object[] { value };
            foreach (var item in values)
            {
                yield return option.Name;
                yield return FormatValue(item);
            }
        }

        static string FormatValue(object value)
        {
            return value switch
            {
                FileSystemInfo info => info.FullName,
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };
        }

        void ValidateWorkflowActions(CommandResult result)
        {
            var workflowResult = result.GetResult(Workflow);
            if (workflowResult?.Tokens.Count > 0 && !Directory.Exists(workflowResult.Tokens[0].Value))
                return;

            foreach (var option in new Option[] { Check, ExportImage })
            {
                if (result.GetResult(option) is { Implicit: false })
                    result.AddError($"The {option.Name} option requires a workflow file.");
            }
        }

        static void ValidateWorkflow(ArgumentResult result)
        {
            foreach (var token in result.Tokens)
            {
                var path = token.Value;
                if (path.StartsWith("-") &&
                    !path.EndsWith(NuGet.Constants.BonsaiExtension, StringComparison.OrdinalIgnoreCase) &&
                    !Directory.Exists(path))
                {
                    result.AddError($"Unrecognized command or argument '{path}'.");
                }
            }
        }

        static float ParseScale(ArgumentResult result)
        {
            var token = result.Tokens[0].Value;
            if (float.TryParse(token, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var scale) &&
                scale > 0 && !float.IsInfinity(scale))
                return scale;

            result.AddError($"The scale factor '{token}' is not a positive number.");
            return default;
        }

        static Dictionary<string, string> ParsePropertyAssignments(ArgumentResult result)
        {
            var assignments = new Dictionary<string, string>();
            foreach (var token in result.Tokens)
            {
                PropertyAssignment assignment;
                try { assignment = PropertyAssignment.Parse(token.Value); }
                catch (ArgumentException)
                {
                    result.AddError($"The property assignment '{token.Value}' is not in the form name=value.");
                    return null;
                }

                if (assignments.ContainsKey(assignment.Name))
                {
                    result.AddError($"The property '{assignment.Name}' is assigned more than once.");
                    return null;
                }

                assignments.Add(assignment.Name, assignment.Value);
            }

            return assignments;
        }
    }
}
