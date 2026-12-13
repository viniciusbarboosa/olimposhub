using System.Collections.Concurrent;
using OlimposHub.Infrastructure.Argos.Scheduler;

namespace OlimposHub.Worker.Scheduler;

/// <summary>
/// Laço do Argos Agendador: a cada <see cref="PollInterval"/> manda sinal de vida, reserva os agendamentos vencidos
/// e roda cada um em paralelo (no máximo <see cref="MaxParallel"/> chamadas ao mesmo tempo).
/// Só reserva o que consegue rodar na hora: o que sobrar fica para a próxima volta.
/// </summary>
public sealed class SchedulerWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<SchedulerWorker> logger)
    : BackgroundService
{
    // Padrão 20 s. Para depurar mais rápido no PC: "Scheduler:PollSeconds" (mínimo 2) no appsettings.Development.json.
    private readonly TimeSpan PollInterval = TimeSpan.FromSeconds(Math.Max(2, configuration.GetValue("Scheduler:PollSeconds", 20)));
    private const int MaxParallel = 10;

    private readonly SemaphoreSlim _slots = new(MaxParallel, MaxParallel);
    private readonly ConcurrentDictionary<Task, byte> _inFlight = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Agendador do Argos iniciado (verifica a cada {Seconds} s, até {Max} chamadas em paralelo).",
            PollInterval.TotalSeconds, MaxParallel);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Mongo fora do ar, por exemplo: tenta de novo na próxima volta.
                logger.LogError(ex, "Falha na volta do agendador.");
            }

            try { await Task.Delay(PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }

        // Desligando: espera as chamadas em andamento terminarem (cada uma tem tempo limite do plano).
        await Task.WhenAll(_inFlight.Keys);
        logger.LogInformation("Agendador do Argos parado.");
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var runner = scope.ServiceProvider.GetRequiredService<ScheduleRunner>();
        await runner.BeatAsync(ct);

        var free = _slots.CurrentCount;
        if (free == 0) return;

        var claimed = await runner.ClaimDueAsync(DateTime.UtcNow, free, ct);
        if (claimed.Count > 0)
            logger.LogDebug("Volta do agendador: {Count} agendamento(s) reservado(s) ({Free} vagas livres).", claimed.Count, free);
        foreach (var run in claimed)
        {
            await _slots.WaitAsync(ct);
            var task = RunOneAsync(run, ct);
            _inFlight.TryAdd(task, 0);
            _ = task.ContinueWith(t => _inFlight.TryRemove(t, out _), TaskScheduler.Default);
        }
    }

    private async Task RunOneAsync(ClaimedRun run, CancellationToken ct)
    {
        try
        {
            await Task.Yield(); // libera o laço principal na hora
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ScheduleRunner>().RunAsync(run, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Desligando no meio da chamada.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao executar o agendamento {ScheduleId}.", run.Schedule.Id);
        }
        finally
        {
            _slots.Release();
        }
    }

    public override void Dispose()
    {
        _slots.Dispose();
        base.Dispose();
    }
}
