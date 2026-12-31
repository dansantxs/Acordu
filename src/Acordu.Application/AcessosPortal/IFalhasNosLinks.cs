namespace Acordu.Application.AcessosPortal;

/// <summary>Registro (log) do acerto dos links que falhou depois do envio de um aviso, sem dado do contato.</summary>
public interface IFalhasNosLinks
{
    void Registrar(Guid solicitacaoId, Exception erro);
}
