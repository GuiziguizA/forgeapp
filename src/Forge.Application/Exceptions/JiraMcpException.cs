namespace Forge.Application.Exceptions;

public class JiraMcpException : Exception
{
    public JiraMcpException(string message) : base(message) { }
    public JiraMcpException(string message, Exception inner) : base(message, inner) { }
}
