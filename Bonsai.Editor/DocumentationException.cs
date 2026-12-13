using System;

namespace Bonsai.Editor
{
    sealed class DocumentationException : Exception
    {
        public DocumentationException()
            : base()
        { }

        public DocumentationException(string message)
            : base(message)
        { }

        public DocumentationException(string message, Exception innerException)
            : base(message, innerException)
        { }
    }
}
