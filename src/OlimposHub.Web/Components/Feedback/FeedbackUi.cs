using OlimposHub.Domain.Feedback;
using OlimposHub.Infrastructure.Argos;

namespace OlimposHub.Web.Components.Feedback;

/// <summary>Textos e formatação comuns da caixa de sugestões (usuário) e da tela do admin.</summary>
public static class FeedbackUi
{
    public static string KindLabel(FeedbackKind kind) => kind switch
    {
        FeedbackKind.Bug => "🐞 Bug",
        _ => "💡 Sugestão",
    };

    public static string KindClass(FeedbackKind kind) => kind switch
    {
        FeedbackKind.Bug => "bg-red-50 text-red-700 dark:bg-red-500/10 dark:text-red-300",
        _ => "bg-amber-50 text-amber-800 dark:bg-amber-500/10 dark:text-amber-300",
    };

    public static string StatusLabel(FeedbackStatus status) => status switch
    {
        FeedbackStatus.Answered => "✓ Respondido",
        _ => "⏳ Aguardando resposta",
    };

    public static string StatusClass(FeedbackStatus status) => status switch
    {
        FeedbackStatus.Answered => "bg-brand-50 text-brand-700 dark:bg-brand-500/10 dark:text-brand-300",
        _ => "bg-gray-100 text-gray-600 dark:bg-white/5 dark:text-gray-400",
    };

    /// <summary>"25/12/2026 14:30" no fuso do Argos.</summary>
    public static string When(DateTime utc, ArgosOptions options) => options.ToLocal(utc).ToString("dd/MM/yyyy HH:mm");
}
