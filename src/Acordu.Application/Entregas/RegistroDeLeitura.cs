using Acordu.Application.Abstractions;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;

namespace Acordu.Application.Entregas;

/// <summary>
/// Registra a leitura de uma entrega formal pelo contato (RF-POR-10; F17, design D2, D3 e D4; F17d). Chamado pelo download
/// do portal (<see cref="Portal.DownloadPortal"/>) depois de conferida a visibilidade do anexo e antes de a URL sair: uma
/// falha aqui sobe e nenhuma URL é entregue sem leitura.
/// <list type="bullet">
/// <item>Anexo que não é entrega: nada é gravado e nenhuma transação é aberta (F17-20).</item>
/// <item>Entrega: trava a linha (a mesma trava da desmarcação, convenções §1) e, numa consulta posterior, procura a leitura
/// do contato pela via; sem ela, grava a primeira (F17-16, F17-18, F17-19); com ela, só a última muda (F17-17). A leitura
/// que é a primeira da entrega emite <c>EntregaLida</c>, o aviso a quem marcou e ao responsável (F17e; design D7).</item>
/// <item>A entrega sumiu depois da trava (a desmarcação venceu e fez commit): o pedido é de anexo comum, sem leitura (F17-14).</item>
/// </list>
/// A leitura é rastro: grava também na empresa só leitura (F17-28; ADR 0015), onde a outbox descarta o aviso (F17-53).
/// Nunca vai à trilha (F17-13).
/// </summary>
public sealed class RegistroDeLeitura
{
    private readonly IEntregasFormais _entregas;
    private readonly IUnitOfWork _unidade;
    private readonly TimeProvider _relogio;

    public RegistroDeLeitura(IEntregasFormais entregas, IUnitOfWork unidade, TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(entregas);
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(relogio);
        _entregas = entregas;
        _unidade = unidade;
        _relogio = relogio;
    }

    /// <summary>Verdadeiro se a leitura foi gravada (o anexo era entrega depois da trava).</summary>
    public async Task<bool> RegistrarAsync(Guid anexoId, Guid contatoId, ViaLeitura via, CancellationToken cancellationToken = default)
    {
        // Sem trava nem transação para o anexo comum, o caso de quase todo download. Uma marcação gravada logo depois desta
        // consulta não conta: pedido anterior à marcação não é leitura (F17-02).
        if (!await _entregas.MarcadoAsync(anexoId, cancellationToken))
            return false;

        var entrega = await _entregas.TravarAsync(anexoId, cancellationToken);
        if (entrega is null)
        {
            // A desmarcação venceu: só fecha a transação aberta pela trava, sem gravar nada.
            await _unidade.SalvarAsync(cancellationToken);
            return false;
        }

        // O instante é lido com a trava na mão: pedidos da mesma entrega entram em fila e a última leitura não volta.
        var agora = _relogio.GetUtcNow();
        var leitura = await _entregas.LeituraAsync(entrega.Id, contatoId, via, cancellationToken);
        if (leitura is null)
        {
            // A primeira da entrega (nenhuma leitura de ninguém, por nenhuma via) é conferida também depois da trava: duas
            // leituras juntas de contatos diferentes entram em fila e só a primeira gravada emite o aviso (F17-36).
            var primeiraDaEntrega = !await _entregas.LidaAsync(entrega.Id, cancellationToken);
            _entregas.AdicionarLeitura(LeituraEntrega.Registrar(Guid.CreateVersion7(), entrega, contatoId, via, agora, primeiraDaEntrega));
        }
        else
            leitura.RegistrarDeNovo(agora);

        await _unidade.SalvarAsync(cancellationToken);
        return true;
    }
}
