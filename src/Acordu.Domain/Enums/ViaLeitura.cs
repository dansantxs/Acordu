namespace Acordu.Domain.Enums;

/// <summary>
/// Por onde o contato pediu o arquivo de uma entrega formal (F17, design D4): PORTAL é a conta do portal; LINK é a sessão
/// aberta pelo link da solicitação (RF-POR-08), sempre em nome do contato do link.
/// </summary>
public enum ViaLeitura
{
    Portal = 1,
    Link = 2,
}
