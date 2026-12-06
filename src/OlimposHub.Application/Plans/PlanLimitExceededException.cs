namespace OlimposHub.Application.Plans;

/// <summary>Ação bloqueada pelo limite do plano (mensagem pronta para mostrar ao usuário).</summary>
public sealed class PlanLimitExceededException(string message) : Exception(message);
