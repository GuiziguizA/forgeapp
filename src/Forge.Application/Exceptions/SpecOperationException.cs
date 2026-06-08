namespace Forge.Application.Exceptions;

public class SpecOperationException : Exception
{
    public SpecOperationException(string message) : base(message) { }
    public SpecOperationException(string message, Exception inner) : base(message, inner) { }
}
