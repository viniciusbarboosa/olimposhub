using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using OlimposHub.Application.Admin;
using OlimposHub.Web.Auth;

namespace OlimposHub.Web.Components.Admin;

/// <summary>
/// Base das páginas /admin. O papel vem do <b>banco</b> a cada abertura (não do cookie):
/// promover ou rebaixar vale na hora, sem a pessoa sair e entrar de novo.
/// Quem não é admin vê "Página não encontrada" (a área não se anuncia).
/// </summary>
public abstract class AdminPageBase : ComponentBase
{
    [CascadingParameter] private Task<AuthenticationState> AuthenticationState { get; set; } = default!;
    [Inject] protected IAdminUserService AdminUsers { get; set; } = default!;

    protected Guid AdminId { get; private set; }

    /// <summary>null = conferindo; false = não é admin.</summary>
    protected bool? IsAdmin { get; private set; }

    protected override async Task OnInitializedAsync()
    {
        AdminId = (await AuthenticationState).User.GetUserId();
        IsAdmin = await AdminUsers.IsAdminAsync(AdminId);
        if (IsAdmin == true) await LoadAsync();
    }

    /// <summary>Carrega os dados da página (só roda para admin).</summary>
    protected abstract Task LoadAsync();
}
