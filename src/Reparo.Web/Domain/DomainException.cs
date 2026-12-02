namespace Reparo.Web.Domain;

/// <summary>A business rule was broken. The message is safe to show to the user (Spanish).</summary>
public sealed class DomainException(string message) : Exception(message);
