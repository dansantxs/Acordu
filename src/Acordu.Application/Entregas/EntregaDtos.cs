using Acordu.Application.Common;
using Acordu.Domain.Enums;

namespace Acordu.Application.Entregas;

/// <summary>
/// O detalhe de uma entrega formal para a equipe (F17, design §1.2 "DTOs da equipe"; contrato §7): a resposta do
/// <c>PUT /anexos/{id}/entrega</c> (F17b) e do <c>GET</c> (F17c). Nomes lidos do cadastro na hora (D10). Nunca no portal
/// (ADR 0002).
/// </summary>
public sealed record EntregaDto(
    Guid AnexoId,
    string NomeArquivo,
    Guid SolicitacaoId,
    DateTimeOffset EnviadaEm,
    DateTimeOffset MarcadaEm,
    Referencia MarcadaPor,
    PrimeiraLeituraDto? PrimeiraLeitura,
    IReadOnlyList<LeituraEntregaDto> Leituras);

/// <summary>A primeira leitura da entrega (a situação "lida em … por …"); nula enquanto não lida.</summary>
public sealed record PrimeiraLeituraDto(DateTimeOffset Em, Referencia Contato, ViaLeitura Via);

/// <summary>Uma leitura por (contato, via), da primeira para a última (F17-30).</summary>
public sealed record LeituraEntregaDto(Referencia Contato, ViaLeitura Via, DateTimeOffset PrimeiraEm, DateTimeOffset UltimaEm);
