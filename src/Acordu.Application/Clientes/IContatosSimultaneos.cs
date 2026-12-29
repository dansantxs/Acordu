namespace Acordu.Application.Clientes;

/// <summary>
/// A corrida entre duas gravações do mesmo e-mail num cliente (#401): o domínio confere os contatos que leu, e quem grava
/// depois só é barrado pelo índice único do banco.
/// </summary>
public interface IContatosSimultaneos
{
    /// <summary>
    /// Verdadeiro só para a falha do índice dos contatos ativos ao salvar pela unidade de trabalho; nenhuma outra é
    /// reconhecida.
    /// </summary>
    bool EmailGravadoNoMeio(Exception excecao);
}
