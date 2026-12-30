namespace Acordu.Infrastructure.Persistence;

/// <summary>
/// SQL de dados usado por migrations, aqui para o teste de integração rodar o mesmo texto (as migrations só têm o
/// esquema conferido).
/// </summary>
public static class ScriptsDeDados
{
    /// <summary>
    /// F9 (RF-AUT-06): as empresas anteriores ao F9 ganham o criador (o Dono mais antigo; os Ids de vínculo são UUIDv7,
    /// então a ordem do Id é a de criação) e ficam liberadas para enviar, como já faziam (spec do F9, F9-27).
    /// </summary>
    public const string PreencherCriadorELiberacao = """
        UPDATE tenants t
        SET criado_por_usuario_id = (
            SELECT v.usuario_id
            FROM vinculos v
            JOIN papeis p ON p.id = v.papel_id
            WHERE v.tenant_id = t.id AND p.padrao AND p.nome = 'Dono'
            ORDER BY v.id
            LIMIT 1)
        WHERE t.criado_por_usuario_id IS NULL;
        UPDATE tenants SET envio_liberado_em = now() WHERE envio_liberado_em IS NULL;
        """;

    /// <summary>Data do cancelamento das empresas anteriores ao F14 (design do F14, D1).</summary>
    public static readonly DateTimeOffset CanceladasAntesDoF14Em = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// F14 (F14-08, decisão 13 do G2): as empresas anteriores ao F14 (só de teste) ficam CANCELADA, com o cancelamento e
    /// o início do só leitura numa data fixa antiga (<see cref="CanceladasAntesDoF14Em"/>), já fora do prazo do expurgo
    /// sem depender da configuração; o primeiro diário com o expurgo de empresas as apaga (F14-112). Sem fim de teste:
    /// nunca estiveram em teste. A condição pega só as linhas que a coluna nova acabou de receber vazias.
    /// </summary>
    public const string CancelarEmpresasAnterioresAoF14 = """
        UPDATE tenants
        SET situacao = 'CANCELADA',
            cancelada_em = TIMESTAMPTZ '2026-01-01 00:00:00+00',
            somente_leitura_desde = TIMESTAMPTZ '2026-01-01 00:00:00+00',
            fim_do_teste = NULL
        WHERE situacao = '';
        """;

    /// <summary>
    /// F15a (F15-62, design do F15, D8): as mensagens anteriores ao F15 ganham o canal pelo autor: as do contato,
    /// que até aqui só escrevia pelo portal (conta ou link), ficam PORTAL; as da equipe, ACORDU. A condição pega só as
    /// linhas que a coluna nova recebeu vazias.
    /// </summary>
    public const string PreencherCanalDasInteracoes = """
        UPDATE interacoes
        SET canal = CASE WHEN autor_eh_cliente THEN 'PORTAL' ELSE 'ACORDU' END
        WHERE canal = '';
        """;

    /// <summary>
    /// F15b (F15-01, design do F15, D2): as empresas anteriores ao F15, menos a de demonstração, ganham o código de entrada
    /// por e-mail, com o recebimento desligado (o padrão da coluna nova). A aleatoriedade é criptográfica, do próprio Postgres:
    /// <c>gen_random_uuid()</c> (núcleo do PostgreSQL 13+, sobre <c>pg_strong_random</c>, sem extensão), nunca
    /// <c>random()</c>. Cada caractere sai de um byte aleatório do UUID (os bytes 6 e 8 levam a versão e a variante e ficam
    /// de fora), reduzido ao alfabeto de <see cref="Domain.Common.CodigoDeEntrada"/>; o viés de módulo (256 = 8·31 + 8) é
    /// irrelevante para um identificador de roteamento. Colisão com o índice único sorteia de novo. A condição pega só as
    /// linhas que a coluna nova recebeu vazias.
    /// </summary>
    public const string PreencherCodigoEntradaDasEmpresas = """
        DO $$
        DECLARE
            alfabeto CONSTANT text := '23456789abcdefghjkmnpqrstuvwxyz';
            posicoes CONSTANT int[] := ARRAY[0, 1, 2, 3, 4, 5, 7, 9];
            empresa uuid;
            bytes bytea;
            codigo text;
            posicao int;
        BEGIN
            FOR empresa IN SELECT id FROM tenants WHERE codigo_entrada IS NULL AND NOT demonstracao LOOP
                LOOP
                    bytes := decode(replace(gen_random_uuid()::text, '-', ''), 'hex');
                    codigo := '';
                    FOREACH posicao IN ARRAY posicoes LOOP
                        codigo := codigo || substr(alfabeto, get_byte(bytes, posicao) % 31 + 1, 1);
                    END LOOP;
                    BEGIN
                        UPDATE tenants SET codigo_entrada = codigo WHERE id = empresa;
                        EXIT;
                    EXCEPTION WHEN unique_violation THEN
                        -- Código já de outra empresa: sorteia de novo.
                        NULL;
                    END;
                END LOOP;
            END LOOP;
        END $$;
        """;

    /// <summary>
    /// ADR 0017: as ações da área de operação já gravadas na trilha passam do prefixo <c>nebrys.</c> para
    /// <c>operacao.</c>, o nome de <see cref="Application.Auditoria.AcoesAuditoria"/>, para a trilha antiga e a nova se
    /// lerem pelo mesmo nome.
    /// </summary>
    public const string RenomearAcoesDaOperacao = """
        UPDATE auditoria SET acao = 'operacao.' || substr(acao, 8) WHERE acao LIKE 'nebrys.%';
        """;

    /// <summary>O inverso de <see cref="RenomearAcoesDaOperacao"/>, no <c>Down</c>: o código anterior lê o prefixo antigo.</summary>
    public const string DesfazerAcoesDaOperacao = """
        UPDATE auditoria SET acao = 'nebrys.' || substr(acao, 10) WHERE acao LIKE 'operacao.%';
        """;

    /// <summary>
    /// No <c>Down</c> da migration que pôs o fornecedor no aceite (ADR 0017): a chave volta a ser conta, texto e versão,
    /// então fica só o aceite mais recente de cada versão, o de quem aceitou com mais de um nome.
    /// </summary>
    public const string UmAceitePorVersao = """
        DELETE FROM aceites_textos a
        USING aceites_textos b
        WHERE a.usuario_id = b.usuario_id AND a.texto = b.texto AND a.versao = b.versao
          AND (a.registrado_em, a.fornecedor) < (b.registrado_em, b.fornecedor);
        """;

    /// <summary>
    /// F20a (ADR 0020, item 5): cada refresh token ativo sem sessão ganha a sua, com o mesmo id do token, o navegador
    /// desconhecido, o tenant do token e a abertura e o último uso na emissão. Os inativos ficam sem sessão (o expurgo de
    /// sessões os apaga). Só pega os tokens ainda sem sessão: rodar de novo não duplica.
    /// </summary>
    public const string SessoesDosRefreshAtivos = """
        INSERT INTO sessoes_conta (id, usuario_id, tenant_atual_id, navegador, sistema, aberta_em, ultimo_uso_em, expira_em)
        SELECT r.id, r.usuario_id, r.tenant_id, 'Navegador desconhecido', '', r.criado_em, r.criado_em, r.expira_em
        FROM refresh_tokens r
        WHERE r.sessao_id IS NULL AND r.consumido_em IS NULL AND r.revogado_em IS NULL AND r.expira_em > now();
        UPDATE refresh_tokens r SET sessao_id = r.id
        FROM sessoes_conta s
        WHERE s.id = r.id AND r.sessao_id IS NULL;
        """;

    /// <summary>
    /// F22a (F22-79, F22-80; design do F22, D6): o aviso "Entrega lida" perde o nome do contato, que ficava copiado no título.
    /// O título novo é montado das tabelas, como o <c>AvisosDeEntrega.TituloGravado</c>, e nunca recortado do antigo: o nome do
    /// arquivo pode conter ", por ". Entrega que não existe mais: só "Entrega lida". Rodar de novo dá o mesmo resultado.
    /// </summary>
    public const string TirarContatoDoAvisoDeEntrega = """
        UPDATE notificacoes n
        SET titulo = coalesce(
            (SELECT left('Entrega lida em #' || s.numero || ': ' || coalesce(a.nome_arquivo, 'arquivo'), 300)
             FROM entregas_formais e
             JOIN solicitacoes s ON s.id = e.solicitacao_id AND s.tenant_id = e.tenant_id
             LEFT JOIN anexos a ON a.id = e.anexo_id
             WHERE e.tenant_id = n.tenant_id AND e.id = substr(n.chave, 14)::uuid),
            'Entrega lida')
        WHERE n.chave LIKE 'entrega-lida:%';
        """;
}
