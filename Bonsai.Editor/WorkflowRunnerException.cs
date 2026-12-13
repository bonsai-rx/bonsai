using System;

namespace Bonsai.Editor
{
    internal sealed class WorkflowRunnerException : Exception
    {
        public WorkflowRunnerException(string workflowStackTrace, Exception innerException)
            : base(innerException.Message, innerException)
        {
            WorkflowStackTrace = workflowStackTrace;
        }

        public string WorkflowStackTrace { get; }

        public override string ToString()
        {
            if (string.IsNullOrEmpty(WorkflowStackTrace))
                return InnerException.ToString();

            return string.Join(
                Environment.NewLine,
                Message,
                WorkflowStackTrace,
                "   --- Runtime exception stack trace ---",
                InnerException.ToString());
        }
    }
}
