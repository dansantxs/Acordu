namespace Acordu.Application.Clientes;

/// <summary>
/// A corrida entre duas gravações do mesmo e-mail (#401) ou do mesmo número de rótulo (F22) num cliente: o domínio confere os
/// contatos que leu, e quem grava depois só é barrado pelo índice único do banco.
/// </summary>
public interface IContatosSimultaneos
{
    /// <summary>
    /// Verdadeiro só para a falha do índice dos contatos ativos ao salvar pela unidade de trabalho; nenhuma outra é
    /// reconhecida.
    /// </summary>
    bool EmailGravadoNoMeio(Exception excecao);

    /// <summary>
    /// Verdadeiro só para a falha do índice do número da anonimização: outro contato do cliente foi anonimizado no meio. A
    /// versão do cliente também divergiu, mas os comandos vão num lote só, e o banco acusa o índice antes de o EF contar as
    /// linhas do cliente (F22-47; design do F22, D5).
    /// </summary>
    bool NumeroGravadoNoMeio(Exception excecao);
}
