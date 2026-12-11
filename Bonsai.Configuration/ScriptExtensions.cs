using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Bonsai.Configuration
{
    public class ScriptExtensions : IDisposable
    {
        const string DefaultProjectName = "Extensions";
        const string ProjectExtension = ".csproj";
        const string ScriptPattern = "*.cs";

        readonly IDictionary<string, PackageReference> packageMap;
        readonly PackageConfiguration packageConfiguration;
        readonly TempDirectory assemblyFolder;
        readonly string scriptsPath;
        readonly string projectChecksum;

        public ScriptExtensions(PackageConfiguration configuration, string outputPath)
        {
            packageConfiguration = configuration;
            packageMap = configuration.GetPackageReferenceMap();
            assemblyFolder = new TempDirectory(outputPath);
            ProjectFullPath = Path.GetFullPath(DefaultProjectName + ProjectExtension);
            scriptsPath = Path.Combine(Path.GetDirectoryName(ProjectFullPath), ProjectName);
            projectChecksum = GetProjectChecksum();
        }

        public string ProjectName
        {
            get { return DefaultProjectName; }
        }

        public string ProjectFullPath { get; private set; }

        public AssemblyName AssemblyName { get; private set; }

        public bool DebugScripts { get; set; }

        public bool UpToDate
        {
            get { return GetProjectChecksum() == projectChecksum; }
        }

        public string[] GetScriptFiles()
        {
            if (!File.Exists(ProjectFullPath) || !Directory.Exists(scriptsPath))
                return Array.Empty<string>();

            return Directory.GetFiles(scriptsPath, ScriptPattern, SearchOption.AllDirectories);
        }

        string GetProjectChecksum()
        {
            string[] scriptFiles;
            try { scriptFiles = GetScriptFiles(); }
            catch (IOException) { scriptFiles = Array.Empty<string>(); }
            catch (UnauthorizedAccessException) { scriptFiles = Array.Empty<string>(); }

            var projectDirectory = Path.GetDirectoryName(ProjectFullPath);
            var inputFiles = scriptFiles.Length > 0 ? scriptFiles.Prepend(ProjectFullPath) : scriptFiles;
            var checksums = new StringBuilder();
            foreach (var inputFile in inputFiles.OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
            {
                var relativePath = inputFile.Substring(projectDirectory.Length + 1);
                checksums.Append(relativePath).Append('\0').Append(GetFileChecksum(inputFile)).Append('\0');
            }

            return GetChecksum(Encoding.UTF8.GetBytes(checksums.ToString()));
        }

        static string GetFileChecksum(string fileName)
        {
            try { return GetChecksum(File.ReadAllBytes(fileName)); }
            catch (IOException) { return string.Empty; }
            catch (UnauthorizedAccessException) { return string.Empty; }
        }

        static string GetChecksum(byte[] data)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();
        }

        public ScriptExtensionsProjectMetadata LoadProjectMetadata()
        {
            if (!File.Exists(ProjectFullPath))
                return default;

            using var stream = File.OpenRead(ProjectFullPath);
            return new ScriptExtensionsProjectMetadata(stream);
        }

        public void RegisterAssembly(string assemblyFile)
        {
            var assemblyName = AssemblyName.GetAssemblyName(assemblyFile);
            var assemblyUri = new Uri(assemblyFile).AbsoluteUri;
            packageConfiguration.AssemblyReferences.Add(assemblyName.Name);
            packageConfiguration.AssemblyLocations.Add(assemblyName.Name, ProcessorArchitecture.MSIL, assemblyUri);
            AssemblyName = assemblyName;
        }

        public void UpdateProjectMetadata(ScriptExtensionsProjectMetadata projectMetadata)
            => File.WriteAllText(ProjectFullPath, projectMetadata.GetProjectXml());

        public void AddAssemblyReferences(IEnumerable<string> assemblyReferences)
        {
            var projectMetadata = LoadProjectMetadata();
            var packageReferences = assemblyReferences
                .Select(assemblyName => packageConfiguration.GetAssemblyPackageReference(assemblyName, packageMap))
                .Where(package => package is not null);

            projectMetadata = projectMetadata.AddPackageReferences(packageReferences);
            UpdateProjectMetadata(projectMetadata);
        }

        public void Dispose()
        {
            assemblyFolder.Dispose();
        }
    }
}
