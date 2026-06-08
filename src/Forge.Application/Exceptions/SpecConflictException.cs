namespace Forge.Application.Exceptions;

public class SpecConflictException : Exception
{
    public SpecConflictException()
        : base("La spec a changé manuellement depuis cette proposition. Redemande à Claude de regénérer.") { }
}
