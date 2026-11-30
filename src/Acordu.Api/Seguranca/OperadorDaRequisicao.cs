using Acordu.Application.AreaOperacao;

namespace Acordu.Api.Seguranca;

/// <summary>
/// O operador da área de operação da requisição (<see cref="IOperadorAtual"/>), definido pela barreira da área
/// (<see cref="BarreiraDaOperacao.ConferirOperadorAsync"/>) depois de conferir a conta no banco. Por escopo, definido uma vez.
/// </summary>
internal sealed class OperadorDaRequisicao : IOperadorAtual
{
    private Guid? _id;

    public Guid Id => _id ?? throw new InvalidOperationException("Sem operador da área de operação nesta requisição.");

    public bool Sistema { get; private set; }

    /// <summary>Marca o escopo como ação do sistema (rota interna do convite aos operadores), sem operador.</summary>
    public void DefinirSistema()
    {
        if (_id is not null)
            throw new InvalidOperationException("O operador já foi definido neste escopo.");
        Sistema = true;
    }

    public void Definir(Guid operador)
    {
        if (operador == Guid.Empty)
            throw new ArgumentException("O operador não pode ser vazio.", nameof(operador));
        if (_id is not null || Sistema)
            throw new InvalidOperationException("O operador já foi definido neste escopo.");
        _id = operador;
    }
}
