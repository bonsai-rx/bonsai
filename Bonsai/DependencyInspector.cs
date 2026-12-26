using Bonsai.Configuration;
using Bonsai.Editor.Layout;
using Bonsai.NuGet;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Versioning;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;

namespace Bonsai
{
    sealed class DependencyInspector : MarshalByRefObject
    {
        static async Task<IDictionary<string, Type>> GetVisualizerMap(PackageConfiguration configuration)
        {
            return await TypeVisualizerLoader
                .GetVisualizerTypes(configuration)
                .Select(descriptor => descriptor.VisualizerTypeName).Distinct()
                .Select(typeName => Type.GetType(typeName, false))
                .Where(type => type is not null)
                .ToDictionary(type => type.FullName);
        }

        static IEnumerable<VisualizerWindowSettings> GetVisualizerSettings(VisualizerLayout root)
        {
            var stack = new Stack<VisualizerLayout>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var layout = stack.Pop();
                foreach (var settings in layout.WindowSettings)
                {
                    yield return settings;
                    if (settings.NestedLayout != null)
                    {
                        stack.Push(settings.NestedLayout);
                    }
                }
            }
        }

        static IEnumerable<Assembly> GetTypeDependencies(Type type)
        {
            yield return type.Assembly;
            if (type.IsGenericType)
            {
                foreach (var typeArgument in type.GetGenericArguments())
                {
                    foreach (var assembly in GetTypeDependencies(typeArgument))
                        yield return assembly;
                }
            }
        }

        static IEnumerable<string> GetWorkflowDependencies(string path, MetadataLoadContext context)
        {
            try
            {
                using var reader = XmlReader.Create(path);
                var metadata = WorkflowBuilder.ReadMetadata(reader, context.LoadFromAssemblyName);
                return metadata.GetReferencedAssemblies().Select(assemblyName => assemblyName.Name);
            }
            catch (Exception ex) when (ex is FileNotFoundException || ex is InvalidOperationException || ex is XmlException)
            {
                throw new InvalidOperationException(
                    $"The dependencies of the workflow '{Path.GetFileName(path)}' could not be resolved. {ex.Message}",
                    ex);
            }
        }

        static IEnumerable<Assembly> GetLayoutDependencies(string path, IDictionary<string, Type> visualizerMap)
        {
            var layout = VisualizerLayout.Load(path);
            foreach (var settings in GetVisualizerSettings(layout))
            {
                var typeName = settings.VisualizerTypeName;
                if (typeName == null) continue;
                if (visualizerMap.TryGetValue(typeName, out Type type))
                {
                    foreach (var assembly in GetTypeDependencies(type))
                        yield return assembly;
                }
            }
        }

        public static Configuration.PackageReference[] GetPackageDependencies(IEnumerable<string> files, PackageConfiguration configuration)
        {
            using var context = LoaderResource.CreateMetadataLoadContext(configuration);
            var scriptEnvironment = new ScriptExtensions(configuration, null);
            var assemblyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { typeof(WorkflowBuilder).Assembly.GetName().Name };
            var visualizerMap = new Lazy<IDictionary<string, Type>>(() => GetVisualizerMap(configuration).Result);

            foreach (var path in files)
            {
                switch (Path.GetExtension(path))
                {
                    case Constants.BonsaiExtension:
                        assemblyNames.AddRange(GetWorkflowDependencies(path, context));
                        break;
                    case Constants.LayoutExtension:
                        assemblyNames.AddRange(GetLayoutDependencies(path, visualizerMap.Value).Select(assembly => assembly.GetName().Name));
                        break;
                }
            }

            var packageMap = configuration.GetPackageReferenceMap();
            var dependencies = assemblyNames.Select(assemblyName =>
                configuration.GetAssemblyPackageReference(assemblyName, packageMap))
                .Where(package => package != null);

            var scriptProjectMetadata = scriptEnvironment.LoadProjectMetadata();
            if (scriptProjectMetadata.Exists)
            {
                dependencies = dependencies.Concat(
                    from id in scriptProjectMetadata.GetPackageReferences()
                    where configuration.Packages.Contains(id)
                    select configuration.Packages[id]);
            }

            return dependencies
                .GroupBy(package => package.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
        }

        static Configuration.PackageReference[] GetPackageDependencies(IEnumerable<IPackageFile> files, PackageConfiguration configuration)
        {
            return GetPackageDependencies(from file in files
                                          let packageFile = file as PhysicalPackageFile
                                          where packageFile is not null
                                          select packageFile.SourcePath,
                                          configuration);
        }

        public static IEnumerable<PackageDependency> GetWorkflowPackageDependencies(
            IEnumerable<IPackageFile> files,
            PackageConfiguration configuration)
        {
            if (configuration is null)
                throw new ArgumentNullException(nameof(configuration));

            return from dependency in GetPackageDependencies(files, configuration)
                   let versionRange = new VersionRange(NuGetVersion.Parse(dependency.Version), includeMinVersion: true)
                   select new PackageDependency(dependency.Id, versionRange);
        }
    }
}
