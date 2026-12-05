namespace GreenCharge.Domain;

/// <summary>Domain rule violation with a code exposed to the client (the <c>code</c> field in ProblemDetails).</summary>
public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
