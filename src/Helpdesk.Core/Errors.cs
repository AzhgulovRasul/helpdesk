namespace Helpdesk.Core;

public enum ErrorKind { Invalid, Unauthorized, Forbidden, NotFound, Conflict }

public class DomainException(ErrorKind kind, string message) : Exception(message)
{
    public ErrorKind Kind { get; } = kind;
}
