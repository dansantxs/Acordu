import type { CaminhoNavegacao } from '@/features/casca/navegacao'
import type { CapturaAjuda } from './capturas'
import { textoDoFornecedor } from '@/shared/config/fornecedor'

/**
 * Conteúdo do manual (marco do manual, decisão 2): texto no código, versionado junto com as telas. Quem muda uma tela
 * atualiza a seção dela no mesmo PR (convenções §4). `permissoes`: qualquer uma basta; vazio = todos da equipe.
 */
export interface SecaoAjuda {
    id: string
    titulo: string
    grupo: 'comecar' | 'telas' | 'conceitos'
    permissoes: string[]
    /** Tela que a seção explica, para o botão "Abrir a tela". */
    tela?: CaminhoNavegacao | '/conta'
    resumo: string
    passos?: string[]
    dicas?: string[]
    /** Capturas da tela com a empresa de demonstração (geradas pelo bot; ver `capturas.ts`). */
    imagens?: { captura: CapturaAjuda; legenda: string }[]
}

/** O que mostra que o passo foi feito, no cartão do Hoje (M5). Sem chave, o passo é só orientação. */
export type ChaveProgresso =
    | 'empresa'
    | 'calendario'
    | 'equipe'
    | 'clientes'
    | 'contratos'
    | 'portal'
    | 'solicitacoes'
    | 'tarefas'
    | 'recorrencias'

export interface PassoInicial {
    titulo: string
    progresso?: ChaveProgresso
    texto: string
    permissoes: string[]
    para: CaminhoNavegacao | '/configuracoes/empresa' | '/configuracoes/calendario' | '/configuracoes/equipe'
    secao: string
}

/** A ordem de uso de uma empresa nova (Primeiros passos). */
export const PRIMEIROS_PASSOS: PassoInicial[] = [
    {
        titulo: 'Configure a empresa',
        progresso: 'empresa',
        texto: 'Nome, para onde vão as respostas dos clientes e o SLA padrão dos contratos.',
        permissoes: ['configuracao.gerenciar'],
        para: '/configuracoes/empresa',
        secao: 'configuracoes',
    },
    {
        titulo: 'Ajuste o calendário',
        progresso: 'calendario',
        texto: 'Fuso, horário de cada dia e feriados: é com eles que o SLA conta as horas úteis.',
        permissoes: ['configuracao.gerenciar'],
        para: '/configuracoes/calendario',
        secao: 'configuracoes',
    },
    {
        titulo: 'Convide a equipe',
        progresso: 'equipe',
        texto: 'Cada pessoa entra com um papel (Dono, Membro, Leitor ou um sob medida) e uma capacidade semanal.',
        permissoes: ['usuario.convidar'],
        para: '/configuracoes/equipe',
        secao: 'configuracoes',
    },
    {
        titulo: 'Cadastre os clientes',
        progresso: 'clientes',
        texto: 'Com os contatos de cada um: são eles que recebem os avisos e podem usar o portal.',
        permissoes: ['cliente.gerenciar'],
        para: '/clientes',
        secao: 'clientes',
    },
    {
        titulo: 'Crie os contratos',
        progresso: 'contratos',
        texto: 'Mensal fixo, banco de horas ou avulso, com os prazos de SLA combinados.',
        permissoes: ['contrato.gerenciar'],
        para: '/contratos',
        secao: 'contratos',
    },
    {
        titulo: 'Convide os contatos para o portal',
        progresso: 'portal',
        texto: 'Na ficha do cliente, aba Contatos e portal. O cliente passa a abrir e acompanhar solicitações sozinho.',
        permissoes: ['portal.gerenciar_acessos'],
        para: '/clientes',
        secao: 'clientes',
    },
    {
        titulo: 'Atenda as solicitações',
        progresso: 'solicitacoes',
        texto: 'A fila mostra o que chegou, com o prazo de cada uma. Assuma, converse com o cliente e resolva.',
        permissoes: ['solicitacao.ver'],
        para: '/solicitacoes',
        secao: 'solicitacoes',
    },
    {
        titulo: 'Organize o trabalho em tarefas',
        progresso: 'tarefas',
        texto: 'Tarefas soltas, de uma solicitação ou de um projeto; o cronômetro aponta as horas ao parar.',
        permissoes: ['tarefa.ver'],
        para: '/tarefas',
        secao: 'tarefas',
    },
    {
        titulo: 'Automatize o que se repete',
        progresso: 'recorrencias',
        texto: 'Recorrências criam sozinhas a tarefa do fechamento do mês, da revisão da semana…',
        permissoes: ['recorrencia.gerenciar'],
        para: '/recorrencias',
        secao: 'recorrencias',
    },
    {
        titulo: 'Acompanhe',
        texto: 'Agenda para planejar a semana, Panorama para os números do mês e Horas para conferir o apontado.',
        permissoes: [],
        para: '/agenda',
        secao: 'agenda',
    },
]

/**
 * Dicas comuns às listagens na tabela (F19g, F19h): escolher as colunas, exportar e usar pelo teclado. A ordem e o
 * filtro dependem das colunas de cada lista e ficam na seção dela.
 */
const DICAS_DA_TABELA = [
    '"Colunas" mostra ou esconde as colunas da lista; a que identifica a linha (o cliente, o projeto, a tarefa, a solicitação) fica sempre. A escolha vale só para você e só neste navegador (em outro aparelho, a lista abre com as colunas padrão), e "Restaurar colunas" volta ao padrão.',
    '"Exportar CSV" baixa a lista inteira, de todas as páginas, com os filtros, a ordem e as colunas que você não escondeu em "Colunas", num arquivo que o Excel abre. Até 10.000 linhas: acima disso, filtre antes de exportar.',
    'Pelo teclado: Tab passa pelos filtros de cima, por "Colunas" e "Exportar CSV" e entra na tabela; dentro dela, as setas andam pelos cabeçalhos, pelos filtros e pelas linhas, e Enter ou Espaço no cabeçalho ordena.',
]

export const SECOES_AJUDA: SecaoAjuda[] = [
    {
        id: 'atalhos',
        titulo: 'Como o Acordu funciona',
        grupo: 'comecar',
        permissoes: [],
        resumo: 'Algumas coisas valem para todas as telas e economizam tempo.',
        dicas: [
            'A barra lateral segue a ordem do trabalho: Hoje e Agenda; Cadastros (clientes e contratos, feitos antes de atender); Atendimento (solicitações, tarefas, projetos e recorrências); Acompanhamento (horas trabalhadas e panorama); e, no fim, Configurações, Novidades e Ajuda. As seções das telas, aqui no manual, seguem a mesma ordem.',
            'Ctrl+K (ou Cmd+K no Mac) abre a busca: vá para qualquer tela, encontre um cliente ou uma solicitação pelo número e crie coisas novas sem sair de onde está.',
            'Os filtros ficam no endereço da página: copie o link para mostrar a alguém exatamente a mesma lista, ou volte a ela pelo histórico.',
            'Detalhes abrem num painel ao lado da lista. Esc fecha o painel e devolve você à linha de onde saiu.',
            'Várias mudanças mostram um aviso com "Desfazer" por alguns segundos: trocar responsável, prioridade, mover no quadro, inativar categoria.',
            'Tudo que se arrasta também tem o menu "⋯ Mover para", para usar pelo teclado ou no celular.',
            'As telas se atualizam sozinhas quando alguém da equipe muda algo: não é preciso recarregar.',
            'O tema claro ou escuro e o couro (Café, Conhaque ou Bordô) ficam no menu com o seu nome, no pé da barra lateral. A escolha vale só para você, neste navegador.',
            'O botão "?" no topo de cada tela abre a explicação dela aqui.',
        ],
    },
    {
        id: 'novidades',
        titulo: 'Novidades',
        grupo: 'comecar',
        permissoes: [],
        tela: '/novidades',
        resumo: 'O que muda no Acordu a cada atualização, explicado para quem usa.',
        dicas: [
            'Um ponto ao lado de "Novidades", na barra lateral, avisa quando há algo que você ainda não viu. Abrir a tela apaga o ponto.',
            'O "já vi" fica guardado neste navegador: em outro computador, o ponto aparece de novo.',
        ],
    },
    {
        id: 'hoje',
        titulo: 'Hoje',
        grupo: 'telas',
        permissoes: [],
        tela: '/',
        resumo: 'O seu início: o que está com você hoje, o que espera o cliente, a sua semana e as horas que já apontou.',
        passos: [
            '"Solicitações com você" vem pelo prazo de solução: a bolinha mostra o SLA (verde no prazo, âmbar em risco, vermelha estourada).',
            '"Tarefas de hoje" junta as que estão em andamento, as planejadas para hoje e as atrasadas.',
            '"Esperando resposta" lembra o que está parado com o cliente ou com terceiros.',
            '"Sua semana" compara as horas planejadas com a sua capacidade, dia a dia.',
            '"Avisos" repete os últimos avisos do sino.',
        ],
        dicas: [
            'Para quem configura a empresa, enquanto ela é nova, o cartão "Primeiros passos" mostra o que já foi feito e o que falta. "Dispensar" esconde o cartão neste navegador; ele também some quando tudo estiver feito.',
            'Na empresa em teste que ainda não tem dados, quem configura a empresa vê "Quer ver o Acordu com dados?": "Carregar dados de exemplo" cria clientes, contatos, contratos, solicitações, tarefas e horas fictícios, sem enviar e-mail a ninguém. A oferta some quando a empresa tem dados próprios.',
            'Com os exemplos carregados, "Apagar dados de exemplo" tira os clientes marcados como exemplo e tudo o que é deles, inclusive o que a equipe criou dentro deles. O que você cadastrou fora dos exemplos fica.',
        ],
        imagens: [
            {
                captura: 'hoje',
                legenda: 'O Hoje de quem atende: solicitações com você, tarefas do dia, a semana e as horas apontadas.',
            },
        ],
    },
    {
        id: 'agenda',
        titulo: 'Agenda',
        grupo: 'telas',
        permissoes: ['solicitacao.ver', 'tarefa.ver', 'projeto.ver', 'recorrencia.ver', 'contrato.ver'],
        tela: '/agenda',
        resumo: 'A visão da equipe no tempo: o que vence, o que está planejado e quem está sobrecarregado.',
        passos: [
            'Linha do tempo: duas semanas úteis, com uma faixa por pessoa (ou por cliente). Projetos aparecem como barras; recorrências futuras e o fim de contratos, tracejados.',
            'A coluna "Atrasados" mostra o que ficou para trás. A coluna de hoje fica destacada.',
            'Plano da semana: uma coluna por pessoa e uma linha por dia. Arraste uma tarefa para outro dia ou para outra pessoa para replanejar; o aviso tem "Desfazer".',
            'No cabeçalho de cada pessoa, as horas planejadas contra a capacidade da semana.',
        ],
        dicas: [
            'Solicitações seguem o prazo do SLA e recorrências seguem a regra: aparecem, mas não se arrastam.',
            'O que cai no sábado ou domingo aparece na sexta.',
            'Na linha do tempo, a borda do item mostra a situação: vermelha, vencido ou violado; âmbar, em risco; verde com ✓, concluído; tracejada, previsto. "pausado" no começo é a solicitação aguardando o cliente, com o prazo parado. No Plano da semana, a tarefa só marca vencida, em vermelho.',
        ],
        imagens: [
            { captura: 'agenda', legenda: 'Linha do tempo com uma faixa por pessoa nas duas semanas úteis.' },
            { captura: 'agenda-plano', legenda: 'Plano da semana: uma coluna por pessoa, uma linha por dia.' },
        ],
    },
    {
        id: 'clientes',
        titulo: 'Clientes',
        grupo: 'telas',
        permissoes: ['cliente.ver'],
        tela: '/clientes',
        resumo: 'O cadastro dos clientes e, na ficha de cada um, tudo o que acontece com ele.',
        passos: [
            'Cadastre o cliente começando pelo CPF ou CNPJ: com o CNPJ, o Acordu busca os dados abertos da Receita e preenche o que estiver vazio (nome, razão social, endereço e telefone). Depois, responsável na equipe e etiquetas.',
            'Para trazer muitos de uma vez, use "Importar": escolha Clientes ou Contatos, baixe o modelo, preencha na planilha, salve em CSV e escolha o arquivo. A prévia mostra, linha por linha, o que é novo, o que já existe e o que tem erro. Nada é gravado antes de você confirmar.',
            'Na ficha: Resumo (régua dos contratos), Em aberto, Contratos, Contatos e portal, Arquivos e Movimentos.',
            'Em "Contatos e portal", adicione os contatos e convide para o portal. "Só as próprias" mostra ao contato só as solicitações dele; "Todas do cliente", todas.',
            'Ao lado do telefone do cliente e de cada contato, "WhatsApp" abre a conversa no WhatsApp numa aba nova. Telefone sem DDI é tratado como do Brasil (+55); para outro país, cadastre com + e o código. O Acordu não envia nem guarda a conversa.',
        ],
        dicas: [
            'O telefone que vem da Receita costuma ser do escritório de contabilidade: confira antes de salvar. O e-mail não vem, e para empresário individual (MEI) os dados abertos não trazem rua nem telefone: o Acordu usa CEP, bairro e cidade e completa a rua pelo CEP. Se a empresa não estiver ativa na Receita, aparece um aviso, mas dá para salvar.',
            'Inativar um cliente tira o acesso de todos os contatos ao portal; reativar não devolve: é preciso convidar de novo.',
            'Inativar ou anonimizar um contato? Inativar tira o acesso ao portal e os avisos, mas guarda os dados dele, e dá para reativar. Anonimizar é para quando a pessoa pede a exclusão dos dados dela: apaga o nome, o e-mail, o telefone e o cargo, e não tem volta. "Anonimizar" fica ao lado de cada contato, também dos inativos, e pede que você digite o nome dele para confirmar.',
            'Depois de anonimizar, o histórico continua, com "Contato removido" e um número no lugar do nome. O que está escrito nas solicitações e nas mensagens, os anexos e os dados do cliente ficam como estão: se o nome da pessoa também está no cadastro do cliente, edite-o na ficha.',
            'O contato anonimizado não recebe mais avisos nem entra no portal, e as solicitações em aberto dele seguem com a equipe. Se a pessoa também é contato de outro cliente, anonimize cada cadastro à parte: a janela mostra em quais clientes o mesmo e-mail está. Se ela voltar, cadastre um contato novo; ele não se liga ao histórico antigo.',
            '"Arquivos" junta os anexos de todas as conversas e comentários do cliente.',
            'Cliente com a marca "exemplo" é dos dados de exemplo: fictício, e sai com tudo o que é dele quando os exemplos são apagados no Hoje.',
            'Importe os clientes antes dos contatos: cada contato entra num cliente já cadastrado e ativo, pelo documento ou, sem ele, pelo nome. Importar um contato não o convida para o portal.',
            'A importação só cria: cliente com o mesmo documento, ou com o mesmo nome quando falta o documento em um dos dois, é pulado e não muda em nada. Contato com o e-mail de outro contato ativo do mesmo cliente também.',
            'As linhas com erro ficam de fora, e as outras entram. "Baixar as linhas com erro" traz só elas, com o motivo em cada uma: corrija e envie esse mesmo arquivo.',
            'Cada arquivo leva até 1.000 linhas e 2 MB; se tiver mais, divida. O arquivo exportado em "Exportar CSV" também serve, e o Acordu avisa quais colunas não entram.',
            'A planilha pode apagar o zero do começo ou trocar o CPF ou CNPJ por algo como 1,23E+13. Antes de preencher, formate a coluna Documento como texto.',
            'Na lista, clique no cabeçalho Nome para ordenar: o primeiro clique ordena de A a Z, o segundo de Z a A e o terceiro volta à ordem de sempre. A ordem vale para a lista inteira, não só para a página, e fica no endereço.',
            'Para ver os clientes de um responsável ou de uma etiqueta, use o filtro (o funil) no cabeçalho Responsável ou Etiquetas. A busca e "Mostrar inativos" ficam acima da lista. "Limpar filtros" tira a busca e os filtros e mantém "Mostrar inativos" e a ordem.',
            ...DICAS_DA_TABELA,
        ],
        imagens: [
            { captura: 'cliente', legenda: 'A ficha de um cliente, com a régua do contrato e o que está em aberto.' },
            { captura: 'importar-clientes', legenda: 'A prévia da importação, com a situação de cada linha.' },
        ],
    },
    {
        id: 'contratos',
        titulo: 'Contratos',
        grupo: 'telas',
        permissoes: ['contrato.ver'],
        tela: '/contratos',
        resumo: 'O que foi combinado com cada cliente: tipo, horas e prazos de SLA.',
        passos: [
            'Crie o contrato: mensal fixo (franquia por mês, opcional), banco de horas (horas compradas que acumulam) ou avulso.',
            'Os prazos de SLA já vêm com o padrão da empresa; ajuste ao combinado.',
            'Na página do contrato, acompanhe o consumo do mês na régua (marcas de 80% e 100%), as horas e os ajustes.',
            'Abaixo da régua, "Evolução do consumo" mostra os últimos 12 meses da vigência até o mês aberto: no mensal fixo com franquia, o consumido e o contratado (franquia mais ajustes); no banco de horas, o consumido no mês e o saldo no fim dele; no avulso ou sem franquia, só o consumido. O mês que passou do contratado, ou que terminou com saldo negativo, fica em vermelho e com "passou" escrito.',
            'Clique ou toque num mês do gráfico para abrir aquele mês na página (a régua, os ajustes e o fechamento dele). Pelo teclado, abra "Ver os números" abaixo do gráfico: cada mês é um link, e a tabela traz todos os números e o excedente de quem passou.',
            'Ao fim do mês, feche o mês (no contrato ou em lote, pelo botão "Fechar o mês" da lista).',
        ],
        dicas: [
            'Na lista, clique no cabeçalho Cliente ou Vigência para ordenar: o primeiro clique ordena do menor para o maior, o segundo inverte e o terceiro volta à ordem de sempre. A ordem vale para a lista inteira, não só para a página, e fica no endereço.',
            'Quem pode ver os clientes encontra o filtro por cliente (o funil) no cabeçalho Cliente. "Limpar filtros" tira o filtro e mantém a aba e a ordem.',
            ...DICAS_DA_TABELA,
            '"Ajustar saldo" registra horas extras compradas, cortesias ou correções, com motivo.',
            'Suspender pausa o contrato; encerrar é definitivo.',
        ],
        imagens: [
            {
                captura: 'contrato',
                legenda:
                    'A página de um contrato de banco de horas, com o consumo do mês e a evolução dos últimos meses.',
            },
        ],
    },
    {
        id: 'solicitacoes',
        titulo: 'Solicitações',
        grupo: 'telas',
        permissoes: ['solicitacao.ver'],
        tela: '/solicitacoes',
        resumo: 'A fila de atendimento: tudo que os clientes pedem, pelo portal, por e-mail ou aberto pela equipe.',
        passos: [
            'Abra uma solicitação pelo botão "Nova solicitação" ou pelo Ctrl+K. Escolha o cliente; o contrato ativo dele define o prazo de SLA.',
            'No painel da solicitação, assuma (ou passe para alguém), mude o status e a prioridade.',
            'Converse: "Resposta ao cliente" já vem marcada, vai por e-mail e aparece no portal; "Nota interna" fica só na equipe (dá para mencionar alguém com @) e tem fundo diferente. "Enviar e aguardar o cliente" responde e já põe a solicitação esperando o retorno. A primeira resposta tira a solicitação de "Aberta". Fechada ou cancelada, só aceita nota interna, sem anexo. Cada mensagem mostra por onde chegou: "Acordu", quando é da equipe, ou "Portal", quando o cliente escreveu pelo portal.',
            'Ao resolver ou cancelar, as tarefas que ainda estão abertas aparecem na janela, e dá para concluí-las ou cancelá-las junto. Criar uma tarefa tira a solicitação de "Aberta".',
            'Quando terminar, resolva. O cliente aprova a entrega pelo portal, ou a solicitação fecha sozinha depois dos dias configurados.',
            'Crie tarefas a partir da solicitação quando o trabalho tiver etapas.',
        ],
        dicas: [
            'Clique nos cabeçalhos #, Prioridade, Prazo ou Aberta para ordenar: o primeiro clique ordena em ordem crescente, o segundo inverte e o terceiro volta à ordem de sempre (a aberta mais recente primeiro). A Prioridade ordena pela gravidade (Baixa, Média, Alta, Urgente no crescente; Urgente primeiro no decrescente). A ordem vale para a fila inteira, de todas as páginas, e fica no endereço; os links salvos com a ordem de antes continuam abrindo na mesma ordem, menos a por prioridade, que passou a seguir a gravidade.',
            'Responsável (inclusive "Comigo" e "Sem responsável"), Prioridade e Prazo ("Em risco", "Violado") filtram pelo funil no cabeçalho da coluna; as visões, a busca, o cliente, a categoria e "Entrega não lida" ficam acima da tabela. "Em risco" e "Sem responsável" são bons atalhos para o começo do dia. "Limpar filtros" tira todos os filtros e mantém a visão e a ordem.',
            'Os filtros ficam no endereço: os links salvos antes continuam abrindo a fila filtrada. Se você esconder em "Colunas" uma coluna que está filtrando (ou ela não couber na tela), a fila avisa acima da tabela que há filtro numa coluna escondida.',
            'Com uma solicitação aberta no painel, dá para ordenar, filtrar e escolher as colunas sem fechar o painel; a linha dela fica em destaque, e Esc fecha o painel e volta para a linha.',
            'A fila se atualiza sozinha quando alguém da equipe cria ou muda uma solicitação, sem perder a ordem, os filtros, as colunas nem a página.',
            '"Semelhantes" mostra solicitações já resolvidas parecidas, para reaproveitar a solução.',
            'Para quem não tem conta no portal, "Link do portal" manda um acesso sem senha só àquela solicitação.',
            ...DICAS_DA_TABELA,
        ],
        imagens: [
            { captura: 'solicitacoes', legenda: 'A fila com o prazo de SLA de cada solicitação.' },
            { captura: 'solicitacao', legenda: 'O painel de uma solicitação, com a conversa e os dados ao lado.' },
        ],
    },
    {
        id: 'entregas',
        titulo: 'Entrega formal',
        grupo: 'telas',
        permissoes: ['solicitacao.ver'],
        tela: '/solicitacoes',
        resumo: 'Marque um arquivo enviado ao cliente como entrega e saiba se e quando cada contato o abriu, pelo portal ou pelo link da solicitação.',
        passos: [
            'Ao responder ao cliente, marque "Entrega formal" no arquivo que é a entrega. Numa mesma mensagem, um arquivo pode ser entrega e outro não.',
            'Um arquivo já enviado também vira entrega: na conversa, use "Marcar como entrega" ao lado dele. Só os arquivos que a equipe mandou numa resposta ao cliente; os de nota interna e os que o cliente mandou, não.',
            'O arquivo marcado ganha o selo "Entrega", com "não lida" ou "lida em", a data e quem abriu. "Leituras" mostra cada contato que abriu, a primeira e a última vez e por onde: pelo portal ou pelo link da solicitação.',
            'Na fila de solicitações, o filtro "Entrega não lida" mostra as que ainda têm uma entrega que nenhum contato abriu.',
            'Quando um contato abre uma entrega pela primeira vez, quem marcou e o responsável da solicitação recebem um aviso no sino e por e-mail. Para não receber o e-mail, desligue "Entregas" em Minha conta.',
        ],
        dicas: [
            '"Lida" quer dizer que o contato abriu ou baixou o arquivo pelo portal ou pelo link da solicitação. Não dá para saber se ele leu o conteúdo, e a equipe baixando o arquivo não conta.',
            'Quem abre pelo link aparece com o nome do contato para quem o link foi gerado.',
            '"Desmarcar" só existe enquanto ninguém abriu: depois da primeira leitura, a entrega fica como prova.',
            'Marcar e desmarcar pedem a mesma permissão de responder ao cliente, e só com a solicitação ainda aberta. Quem só vê a solicitação vê a situação de cada entrega.',
            'No portal, o cliente vê o selo "Entrega" e o aviso de que, ao abrir o arquivo, a sua empresa fica sabendo. Ele nunca vê quem abriu nem quando, e a aprovação da entrega não depende de abrir os arquivos.',
        ],
        imagens: [
            {
                captura: 'entregas',
                legenda: 'A conversa com duas entregas: uma lida pelo contato, outra ainda não lida.',
            },
        ],
    },
    {
        id: 'triagem',
        titulo: 'Triagem',
        grupo: 'telas',
        permissoes: ['solicitacao.criar'],
        tela: '/triagem',
        resumo: 'Os e-mails que chegaram ao endereço da empresa e não abriram solicitação sozinhos, porque não deu para saber de que cliente são.',
        passos: [
            'Cada linha mostra quem mandou, o assunto, quando chegou e o motivo: remetente desconhecido, contato ou cliente inativo, contato em mais de um cliente, remetente não confirmado ou resposta de quem não é contato da solicitação.',
            'O número ao lado de "Triagem", na barra lateral, diz quantos e-mails estão esperando.',
            'Clique no assunto para abrir o e-mail ao lado da lista: quem mandou, o texto, os anexos (e os que ficaram de fora), os clientes que têm aquele e-mail e, se for resposta, a solicitação a que respondeu.',
            '"Converter em solicitação" abre uma solicitação com o assunto, o texto e os anexos do e-mail: escolha o cliente e o contato (o contato com o e-mail do remetente já vem escolhido). Quem também cadastra clientes pode escolher "Cadastrar … como contato": o remetente vira contato do cliente, e os próximos e-mails dele abrem solicitação sozinhos.',
            '"Juntar a uma solicitação" põe o texto e os anexos na conversa de uma solicitação ainda aberta, como mensagem de um contato do cliente dela; a solicitação a que o e-mail respondeu já vem escolhida. Fechada ou cancelada não recebe: converta em solicitação nova.',
            '"Descartar" apaga o e-mail e os anexos.',
            'Nada é respondido a quem mandou: o e-mail fica aqui até alguém da equipe tratá-lo ou até completar 30 dias, quando é apagado com os anexos.',
        ],
        dicas: [
            'Só aparece para quem pode abrir solicitações. Juntar pede também poder escrever na conversa.',
            'Se outra pessoa tratou o mesmo e-mail ao mesmo tempo, só a primeira ação vale, e a tela avisa que ele já foi tratado.',
        ],
    },
    {
        id: 'tarefas',
        titulo: 'Tarefas',
        grupo: 'telas',
        permissoes: ['tarefa.ver'],
        tela: '/tarefas',
        resumo: 'O trabalho do dia a dia, em lista ou em quadro (A fazer, Fazendo, Concluída).',
        passos: [
            'Crie uma tarefa solta, de uma solicitação ou de um projeto, com responsável, prazo, dia planejado e estimativa.',
            'No quadro, arraste o cartão entre as colunas; o aviso tem "Desfazer".',
            'No painel da tarefa: checklist, comentários com @menções, anexos e quem segue a tarefa.',
            'Use o cronômetro da tarefa: ele fica visível na barra lateral e, ao parar, abre o apontamento já preenchido. Iniciar o cronômetro põe a tarefa em "Fazendo".',
            'Vai começar agora? Marque "Iniciar o cronômetro" ao criar a tarefa.',
            'Se o cronômetro ficar ligado depois do expediente (ou por mais de 10 horas), o indicador pergunta "Ficou ligado?", a janela de parar sugere a duração até o fim do expediente e você recebe um aviso no sino e por e-mail.',
            'Esqueceu de iniciar? Use "Começou antes?" e informe o horário (até 12 horas atrás). Ao parar, a duração vem preenchida e pode ser ajustada; o apontamento sai no dia em que o cronômetro começou.',
            'Ao concluir a última tarefa de uma solicitação, o aviso oferece "Resolver" para fechar a solicitação logo em seguida.',
            'Para levar a tarefa a um projeto, trocar de projeto ou tirá-la, use o campo Projeto no painel: aparecem os projetos em andamento do mesmo cliente. As horas já apontadas passam a contar no projeto novo e continuam no contrato em que foram lançadas.',
        ],
        dicas: [
            'Marque "O cliente vê esta tarefa" para ela aparecer como etapa no portal.',
            'Duração aceita "1h30", "1:30" ou "90" (minutos).',
        ],
        imagens: [{ captura: 'tarefas-quadro', legenda: 'O quadro de tarefas: arraste o cartão para mudar o status.' }],
    },
    {
        id: 'projetos',
        titulo: 'Projetos',
        grupo: 'telas',
        permissoes: ['projeto.ver'],
        tela: '/projetos',
        resumo: 'Entregas maiores, com prazo e estimativa, que agrupam várias tarefas.',
        passos: [
            'Crie o projeto com cliente, contrato, início, prazo e estimativa total.',
            'No painel, acompanhe o progresso (tarefas concluídas e horas apontadas contra a estimativa) e crie as tarefas do projeto.',
            'Quando uma solicitação cresce, use "Criar projeto" no detalhe dela: o projeto já vem com o cliente, o contrato e o título, e leva as tarefas abertas da solicitação, que continuam ligadas a ela.',
            'Conclua ou cancele quando acabar. Se ainda houver tarefas abertas, a confirmação oferece concluí-las ou cancelá-las junto; ao concluir a última tarefa, o aviso oferece concluir o projeto.',
        ],
        dicas: [
            'Clique no cabeçalho Projeto ou Prazo para ordenar: o primeiro clique ordena do menor para o maior, o segundo inverte e o terceiro volta à ordem de sempre. A ordem vale para a lista inteira, não só para a página, e fica no endereço.',
            'Quem pode ver os clientes encontra o filtro por cliente (o funil) no cabeçalho Projeto. "Limpar filtros" tira o filtro e mantém a aba e a ordem.',
            ...DICAS_DA_TABELA,
        ],
        imagens: [
            { captura: 'projetos', legenda: 'Os projetos com status, prazo e estimativa, ordenáveis pelo cabeçalho.' },
        ],
    },
    {
        id: 'recorrencias',
        titulo: 'Recorrências',
        grupo: 'telas',
        permissoes: ['recorrencia.ver'],
        tela: '/recorrencias',
        resumo: 'Tarefas que se repetem e que são criadas sozinhas, já com responsável, checklist e prazo: para um cliente ou para todos os clientes com uma etiqueta.',
        passos: [
            'Crie a recorrência e escolha para quem: "Um cliente" ou "Clientes com uma etiqueta". Depois de criada, essa escolha não muda: para trocar, encerre e crie outra.',
            'Descreva a tarefa (título, responsável, estimativa, checklist) e quando se repete (toda semana, todo mês, a cada 3 meses ou todo ano).',
            'Enquanto você preenche, "Próximas datas" mostra quando as tarefas vão nascer.',
            '"Criar a tarefa quantos dias antes" define a antecedência; o prazo é sempre a data.',
            'Pause para dar um tempo; encerre quando não fizer mais sentido. As tarefas já criadas continuam como estão.',
        ],
        dicas: [
            'Dia 31 em mês mais curto vira o último dia do mês.',
            'Com "Clientes com uma etiqueta", cada data cria uma tarefa para cada cliente ativo que tem a etiqueta naquele dia: o cliente que ganha a etiqueta passa a receber, o que a perde ou é inativado deixa de receber, sem mexer na recorrência. A etiqueta precisa estar escrita igual, com as mesmas maiúsculas e acentos.',
            'Na recorrência por etiqueta, cada tarefa fica com o responsável do cliente; o cliente sem responsável fica com a pessoa escolhida na recorrência.',
            'Em vez de um contrato, a recorrência por etiqueta tem um tipo de contrato: as horas de cada tarefa consomem o contrato daquele tipo do cliente dela, vigente na data do apontamento. O cliente sem contrato do tipo fica com horas avulsas.',
            'Ao digitar a etiqueta, o formulário mostra quantos clientes ativos a têm hoje e a lista deles. No detalhe, "Clientes no alvo hoje" mostra cada cliente com o contrato e o responsável, e "Tarefas geradas" mostra as tarefas de cada data, com o filtro por cliente.',
            'Se nenhum cliente ativo tiver a etiqueta, a recorrência fica salva, mas nenhuma tarefa é gerada: o detalhe e a lista avisam. Confira a etiqueta nos clientes ou edite a recorrência.',
            'Pausar, retomar, editar e encerrar valem para todos os clientes da etiqueta de uma vez.',
            'Na lista, clique no cabeçalho Próxima para ordenar pela próxima data: o primeiro clique ordena da mais próxima para a mais distante, o segundo inverte e o terceiro volta à ordem de sempre (situação, depois a próxima data). A ordem vale para a lista inteira e fica no endereço.',
            'Quem pode ver os clientes encontra o filtro por cliente (o funil) no cabeçalho Tarefa: ele traz as recorrências do cliente e as por etiqueta que o alcançam hoje. "Limpar filtros" tira o filtro e mantém a aba e a ordem.',
            ...DICAS_DA_TABELA,
        ],
        imagens: [
            {
                captura: 'recorrencias',
                legenda: 'As recorrências com a regra e a próxima data, ordenáveis pelo cabeçalho Próxima.',
            },
            {
                captura: 'recorrencia-etiqueta',
                legenda: 'Nova recorrência para os clientes com uma etiqueta, com os clientes que ela alcança hoje.',
            },
        ],
    },
    {
        id: 'horas',
        titulo: 'Horas trabalhadas',
        grupo: 'telas',
        permissoes: [],
        tela: '/horas',
        resumo: 'Os apontamentos da semana, agrupados por dia, com os totais.',
        passos: [
            'Aponte pelo cronômetro (parar = apontar) ou à mão, no painel da tarefa.',
            'Cada apontamento tem descrição interna e, se quiser, uma descrição para o cliente; marque se é faturável e se o cliente vê. Em tarefa que o cliente não vê, o apontamento começa oculto para ele.',
            'Navegue de semana em semana. Quem vê as horas da equipe filtra por pessoa e por cliente.',
        ],
        dicas: [
            'As horas faturáveis consomem do contrato da solicitação (ou da tarefa) e aparecem no extrato do cliente.',
            'Mês fechado não aceita apontamentos novos nem edição.',
        ],
        imagens: [{ captura: 'horas', legenda: 'A semana de apontamentos, agrupada por dia.' }],
    },
    {
        id: 'panorama',
        titulo: 'Panorama',
        grupo: 'telas',
        permissoes: ['dashboard.ver'],
        tela: '/panorama',
        resumo: 'Os números da operação: fila, SLA, horas por cliente, consumo dos contratos e tarefas.',
        passos: [
            'Escolha o período: este mês, o mês passado ou um intervalo.',
            'Cada número leva à lista correspondente (por exemplo, "Sem responsável" abre a fila filtrada).',
            'Em "Horas no período", um gráfico compara as horas faturáveis com as não faturáveis e outro mostra as faturáveis de cada cliente; clique na barra de um cliente para abrir a ficha dele.',
            'Em "Contratos este mês", cada barra é o consumo de um contrato, do mais consumido para o menos: os traços marcam 80% e 100% do contratado, e a barra fica âmbar a partir de 80% e vermelha a partir de 100%. O contrato sem franquia aparece só com as horas usadas.',
            'Em "Ver os números", abaixo de cada gráfico, estão os mesmos números em texto, com o link de cada cliente ou contrato e o "passou do contratado" escrito.',
            'No bloco "Horas no período", "Ver relatório" abre o relatório de horas com o mesmo período, para ver as horas por pessoa, cliente ou contrato.',
        ],
        dicas: [
            'Período sem horas mostra só o total zerado, e sem contrato ativo aparece "Nenhum contrato ativo", sem gráfico vazio.',
        ],
        imagens: [
            {
                captura: 'panorama',
                legenda: 'O Panorama do mês: fila, SLA e os gráficos das horas por cliente e do consumo dos contratos.',
            },
        ],
    },
    {
        id: 'relatorio-horas',
        titulo: 'Relatório de horas',
        grupo: 'telas',
        permissoes: ['apontamento.ver'],
        tela: '/relatorios/horas',
        resumo: 'As horas da equipe num período, agrupadas por pessoa, por cliente ou por contrato, com o faturável e o não faturável.',
        passos: [
            'Escolha o período (de um dia a um ano; o padrão é o mês corrente) e agrupe por pessoa, cliente ou contrato.',
            'Quem vê os clientes filtra por cliente, por etiqueta ou pelo responsável interno do cliente.',
            'Agrupado por contrato, cada contrato com franquia ou banco de horas mostra o contratado, o consumido e o saldo. O contrato que passou aparece destacado, com "Passou" e o saldo negativo.',
            'Em "Exportar CSV", baixe o mesmo relatório para abrir numa planilha, com os tempos em minutos e em horas.',
        ],
        dicas: [
            'O contrato mensal compara o mês inteiro, mesmo que o período comece ou termine no meio dele; com mais de um mês, cada mês aparece numa linha logo abaixo do contrato.',
            'O banco de horas mostra o saldo acumulado até o fim do período (ou até hoje, se o período vai além).',
            'Só as horas faturáveis consomem do contrato; as não faturáveis aparecem na coluna delas.',
            'O cliente não vê o relatório: no portal, ele continua vendo só o extrato do contrato.',
        ],
        imagens: [
            {
                captura: 'relatorio-horas',
                legenda: 'O relatório agrupado por contrato, com o contratado, o consumido e o saldo de cada um.',
            },
        ],
    },
    {
        id: 'configuracoes',
        titulo: 'Configurações',
        grupo: 'telas',
        permissoes: [
            'configuracao.gerenciar',
            'usuario.convidar',
            'usuario.remover',
            'papel.gerenciar',
            'auditoria.ver',
        ],
        tela: '/configuracoes',
        resumo: 'O que vale para a empresa toda. Cada seção aparece para quem tem a permissão dela.',
        passos: [
            'Empresa: a situação da conta (em teste, com o fim do teste; ativa; ou só leitura), nome, "Responder para" (onde chegam as respostas dos clientes) e SLA padrão dos contratos novos. Também o endereço de entrada por e-mail, com o botão "Copiar", e o interruptor "Receber solicitações por e-mail" (veja "Solicitações por e-mail").',
            'Calendário: fuso, expediente de cada dia e feriados ("Sugerir feriados nacionais" preenche o ano).',
            'Portal: logotipo, nome que o cliente vê e dias para a solicitação resolvida fechar sozinha.',
            'Categorias: para organizar e filtrar as solicitações.',
            'Equipe: convites, papel e capacidade semanal de cada pessoa.',
            'Papéis: os padrões e os sob medida, com as permissões por área.',
            'Auditoria: quem fez o quê, numa tabela com Quando, Quem, O que e Item, do mais recente para o mais antigo. Clique em Quando para ver o mais antigo primeiro; o funil de Quando filtra pelo período, o de Quem pela pessoa e o de O que pela ação. "Detalhes" abre, logo abaixo da linha, o que mudou e o IP; "Histórico deste item" mostra só os registros daquele item.',
        ],
        dicas: [
            'Mudar o calendário vale para as solicitações novas; as abertas mantêm o prazo que tinham.',
            'Na auditoria, "Colunas" esconde Quando, Quem ou Item (O que fica sempre); a escolha vale só para você e só neste navegador, e "Restaurar colunas" volta ao padrão. "Exportar CSV" baixa a trilha inteira com os filtros, a ordem e as colunas que você não escondeu em "Colunas", sem o IP e sem o que está em "Detalhes", até 10.000 linhas (acima disso, filtre antes). Se o fim do período vier antes do início, o campo "Até" avisa e nada é baixado.',
            'Pelo teclado, na auditoria: Tab passa por "Colunas" e "Exportar CSV" e entra na tabela; dentro dela, as setas andam pelos cabeçalhos, pelos filtros e pelas linhas, Enter ou Espaço em Quando ordena e Enter em "Detalhes" abre a linha de baixo.',
            textoDoFornecedor(
                'A situação da conta só aparece para ler: para ativar ou cancelar, fale com {{a fornecedor}} (veja "Teste, conta ativa e só leitura").',
            ),
        ],
        imagens: [{ captura: 'configuracoes', legenda: 'Configurações da empresa, com o menu das seções ao lado.' }],
    },
    {
        id: 'conta',
        titulo: 'Minha conta',
        grupo: 'telas',
        permissoes: [],
        tela: '/conta',
        resumo: 'O que é só seu: a senha, o e-mail, o segundo fator e as sessões abertas da sua conta, quais avisos chegam por e-mail, as notificações deste navegador e a sua agenda no calendário.',
        passos: [
            'Abra pelo menu com o seu nome, no pé da barra lateral.',
            'Em "Senha", informe a senha atual e a nova (pelo menos 10 caracteres) e use "Trocar senha". As outras sessões da sua conta são encerradas, em qualquer empresa ou portal; esta continua, e chega um e-mail avisando da troca. Uma troca de e-mail pendente é cancelada. Errar a senha atual conta para o bloqueio, como no login.',
            'Em "E-mail da conta", informe o e-mail novo, confirme com a senha e use "Trocar e-mail". Nada muda até você abrir o link que chega no e-mail novo (vale 48 horas); até lá, você entra com o atual, e "Cancelar a troca" desfaz o pedido. O e-mail atual recebe um aviso com um link "Não fui eu", que cancela a troca. As sessões abertas continuam, e o e-mail de contato que um prestador cadastrou para você no portal não muda.',
            textoDoFornecedor(
                'Se você opera a área {{da fornecedor}}, trocar o e-mail da conta tira você da lista de operadores, que é pelo e-mail: antes, peça para incluir o endereço novo. Desligar o seu segundo fator também fecha a área de operação para você, até ligar de novo.',
            ),
            'Em "Segundo fator", use "Ligar o segundo fator" para a entrada pedir, além da senha, um código de 6 dígitos do celular. Serve qualquer aplicativo autenticador que leia QR code e mostre códigos que mudam a cada 30 segundos. Confirme com a senha, leia o QR code (ou digite a chave em texto) e informe o código que o aplicativo mostrar.',
            'Guarde os códigos de recuperação que aparecem ao ligar: use "Copiar os códigos" ou "Baixar .txt" e deixe-os fora do celular. Eles não são mostrados de novo, e cada um vale uma vez, no lugar do código do aplicativo.',
            'Com o segundo fator ligado, trocar a senha ou o e-mail da conta também pede o código. "Gerar códigos novos" invalida os anteriores, e "Desligar o segundo fator" volta à entrada só com a senha; os dois pedem a senha e o código.',
            'Perdeu ou trocou o celular? Na entrada, escolha "Usar um código de recuperação". Depois, em "Segundo fator", desligue com outro código de recuperação e ligue de novo no aparelho novo.',
            textoDoFornecedor(
                'Sem o aplicativo e sem os códigos de recuperação, só {{a fornecedor}} pode desligar o segundo fator, depois de conferir que é você: use o canal de atendimento. "Esqueci a senha" não o desliga.',
            ),
            'Em "Sessões abertas", veja os navegadores em que a sua conta está aberta, em qualquer empresa ou portal: navegador e sistema, onde, quando abriu e o último uso. A deste navegador vem marcada como "esta sessão".',
            'Não reconhece uma sessão? Use "Encerrar" nela, ou "Encerrar todas as outras", e confirme: quem estiver nela sai na hora e precisa da senha para voltar. Para sair desta, use Sair no menu.',
            'Marque quais avisos também chegam por e-mail; o sino continua mostrando tudo.',
            'Em "Neste navegador", ligue as notificações para ver os avisos como pop-up do sistema (Windows, macOS, Android) enquanto o Acordu estiver aberto, mesmo minimizado. Vale só para o navegador em que você ligou.',
            'Quem aponta horas pode ligar o "Lembrete do cronômetro": no expediente da empresa, com o Acordu aberto, ele avisa quando nenhum cronômetro está rodando há 15, 30 ou 60 minutos.',
            'Gere o link da agenda e cole no Google Agenda, Outlook ou Apple Calendário. O modo discreto esconde títulos e clientes.',
        ],
    },
    {
        id: 'instalar',
        titulo: 'Instalar o Acordu',
        grupo: 'comecar',
        permissoes: [],
        resumo: 'O Acordu pode virar um aplicativo no computador ou no celular, com ícone próprio e janela só dele.',
        passos: [
            'No Chrome ou no Edge (computador ou Android), abra o menu com o seu nome e escolha "Instalar o Acordu". Se a opção não aparecer, o navegador já instalou ou não oferece; procure o ícone de instalar na barra de endereço.',
            'No iPhone ou iPad, abra o Acordu no Safari, toque em Compartilhar e depois em "Adicionar à Tela de Início".',
            'O aplicativo abre direto no Acordu. Sem internet, ele mostra "Sem conexão": nenhum dado de cliente fica guardado no aparelho.',
        ],
        dicas: [
            'No Android (instalado ou no Chrome), o Acordu também mostra as notificações do sistema (ligue em Minha conta > Neste navegador).',
        ],
    },
    {
        id: 'sugerir',
        titulo: 'Sugerir melhoria',
        grupo: 'comecar',
        permissoes: [],
        resumo: 'Achou algo que poderia ser melhor no Acordu? Conte direto para a equipe que faz o sistema.',
        passos: [
            'Abra o menu com o seu nome e escolha "Sugerir melhoria".',
            'Escreva o que poderia ser melhor (de 10 a 2.000 caracteres) e envie. A tela de onde você abriu vai junto, sem os dados dela.',
        ],
        dicas: [
            'Não escreva dados dos seus clientes: a sugestão vai para a equipe do Acordu, fora dos dados da sua empresa.',
            'Quem lê a sugestão vê o nome da empresa, não o seu nome nem o seu e-mail.',
            'Dá para mandar até 5 sugestões por hora.',
        ],
    },
    {
        id: 'sla',
        titulo: 'SLA em horas úteis',
        grupo: 'conceitos',
        permissoes: [],
        resumo: 'O prazo de cada solicitação conta só o expediente da empresa, sem fins de semana e feriados.',
        dicas: [
            'Os prazos vêm do contrato do cliente, por prioridade: primeira resposta e solução.',
            'Em risco: falta pouco para vencer. Violado: o prazo passou.',
            'Esperando o cliente, o relógio para; volta a contar quando ele responde.',
            'Cliente sem contrato ativo: a solicitação fica sem prazo.',
        ],
    },
    {
        id: 'email',
        titulo: 'Solicitações por e-mail',
        grupo: 'conceitos',
        permissoes: [],
        tela: '/configuracoes',
        resumo: 'O cliente abre e acompanha uma solicitação só por e-mail, mandando ao endereço de entrada da empresa.',
        passos: [
            'O endereço de entrada fica em Configurações › Empresa, com o botão "Copiar", para passar aos clientes. Toda a equipe vê o endereço; ligar e desligar o recebimento é de quem gerencia as configurações.',
            'Com o recebimento ligado, o e-mail de um contato ativo de um cliente ativo abre uma solicitação com o próximo número: o assunto vira o título, o texto vira a descrição e os anexos entram na conversa. Com o envio de e-mails da empresa liberado, o contato recebe o aviso de recebida com o número.',
            'Quando o contato (ou um colega dele do mesmo cliente) responde a um aviso, a resposta entra na conversa daquela solicitação, marcada com o canal "E-mail". Os avisos da situação seguem pelo e-mail.',
            'O que não dá para atribuir a um contato (remetente desconhecido, contato ou cliente inativo, contato em mais de um cliente, remetente não confirmado) vai para a Triagem, sem resposta a quem mandou.',
        ],
        dicas: [
            'Com o recebimento desligado, os e-mails ao endereço são ignorados, sem resposta. O que já entrou não muda.',
            'Respostas automáticas (férias, ausência), avisos de entrega, mensagens em massa e spam são ignorados.',
            'Contra enxurradas, há limites por remetente, por solicitação e por empresa; o que passa deles não entra, e quem abre solicitações é avisado no sino.',
            'A empresa de demonstração não tem endereço de entrada.',
        ],
    },
    {
        id: 'cliente-ve',
        titulo: 'O que o cliente vê',
        grupo: 'conceitos',
        permissoes: [],
        resumo: 'O portal mostra uma versão simplificada do atendimento.',
        dicas: [
            'Status para o cliente: Recebida, Em andamento, Esperando você, Concluída ou Cancelada.',
            'Ele vê as respostas ao cliente, nunca as notas internas.',
            'Vê as tarefas marcadas como visíveis (como etapas) e o tempo dos apontamentos visíveis.',
            'Nos arquivos marcados como entrega formal, vê o selo "Entrega" e o aviso de que a abertura fica registrada, mas nunca quem abriu nem quando.',
            'No extrato do contrato, o total soma as horas faturáveis; o que não foi detalhado aparece como "Atendimento".',
        ],
    },
    {
        id: 'contratos-tipos',
        titulo: 'Tipos de contrato e fechamento do mês',
        grupo: 'conceitos',
        permissoes: [],
        resumo: 'Como as horas apontadas viram consumo.',
        dicas: [
            'Mensal fixo: franquia por mês; o que passa aparece como excedente.',
            'Banco de horas: horas compradas que vão sendo usadas; o saldo passa de um mês para o outro.',
            'Avulso: sem franquia, as horas são registradas e cobradas à parte.',
            'Fechar o mês trava os apontamentos daquele mês (ajustes de saldo continuam possíveis, com motivo): é o momento de faturar.',
        ],
    },
    {
        id: 'situacao',
        titulo: 'Teste, conta ativa e só leitura',
        grupo: 'conceitos',
        permissoes: [],
        resumo: textoDoFornecedor(
            'Toda empresa começa com 30 dias de teste. Para continuar depois disso, a conta precisa ser ativada {{pela fornecedor}}.',
        ),
        dicas: [
            'Nos últimos 7 dias do teste, uma faixa no topo de todas as telas mostra quantos dias faltam e com quem falar para ativar.',
            'Os Donos também recebem por e-mail: 7 dias e 1 dia antes do fim do teste, no dia em que a empresa fica só leitura (com a data em que os dados serão apagados) e 7 dias antes de apagar. Antes de confirmar o e-mail de quem criou a empresa, só essa pessoa recebe.',
            'Quando o teste acaba sem ativação (ou a conta é cancelada), a empresa fica só leitura: dá para consultar tudo, inclusive os relatórios e os anexos, mas não criar nem mudar nada. Na importação, o modelo e a prévia funcionam; confirmar, não. Os botões de gravar, os menus ⋯, os campos que salvam ao mudar e o arrastar no quadro e no plano da semana ficam indisponíveis, e a faixa explica desde quando e até quando os dados ficam guardados.',
            'No só leitura continuam valendo entrar, sair, trocar de empresa, a sua senha, o sino, as suas preferências de aviso, o link da agenda, seguir itens, o "Ciente" dos termos e da política e "Sugerir melhoria".',
            'Os dados ficam guardados por 30 dias depois do início do só leitura; depois disso, são apagados. Ativar a conta antes disso devolve tudo como estava.',
            'Nesse tempo, nada sai para os clientes: sem avisos por e-mail, sem recorrências geradas. O portal continua mostrando o que eles já viam, mas não aceita envios.',
            textoDoFornecedor(
                'A situação aparece em Configurações › Empresa. Para ativar ou cancelar, fale com {{a fornecedor}} pelo endereço da faixa.',
            ),
            textoDoFornecedor(
                'O cadastro de uma empresa pede o CPF ou CNPJ de quem contrata, e cada documento tem um período de teste só, mesmo depois que a empresa do primeiro teste é apagada. Para testar de novo com o mesmo documento, fale com {{a fornecedor}}.',
            ),
        ],
    },
    {
        id: 'cadastro',
        titulo: 'Cadastro, convite e lista de espera',
        grupo: 'conceitos',
        permissoes: [],
        resumo: textoDoFornecedor(
            'Por enquanto, uma empresa nova entra no Acordu por convite {{da fornecedor}}. Quem ainda não tem convite pede pela lista de espera.',
        ),
        dicas: [
            'O convite chega por e-mail, com um link que vale por 7 dias e para um cadastro só. O link abre o cadastro com o e-mail convidado, que não dá para trocar.',
            'O cadastro pede o seu nome, uma senha, o nome da empresa e o CPF ou CNPJ de quem contrata. Quem cria a empresa entra como Dono e convida a equipe depois, em Configurações › Equipe.',
            textoDoFornecedor(
                'O e-mail convidado não pode ter conta no Acordu. Se já tiver, a tela avisa: peça {{à fornecedor}} um convite para outro e-mail.',
            ),
            textoDoFornecedor(
                'Convite que venceu, já foi usado ou foi revogado não abre o cadastro: peça outro {{à fornecedor}}.',
            ),
            textoDoFornecedor(
                'Sem convite, a tela de cadastro mostra a lista de espera: nome, e-mail, nome da empresa e, se quiser, o que você quer organizar. {{A fornecedor}} escolhe a quem convidar; entrar na lista não manda e-mail.',
            ),
            'Os convites para a equipe e para o portal são outros: quem convida é a sua empresa, em Configurações › Equipe e na ficha do contato.',
        ],
        imagens: [
            {
                captura: 'cadastro-convite',
                legenda: 'O cadastro aberto pelo link do convite, com o e-mail convidado fixo.',
            },
            { captura: 'lista-espera', legenda: 'Sem convite, a lista de espera aparece no lugar do cadastro.' },
        ],
    },
    {
        id: 'textos-legais',
        titulo: 'Termos de uso e política de privacidade',
        grupo: 'conceitos',
        permissoes: [],
        resumo: 'As regras de uso do Acordu e como os dados são tratados ficam em duas páginas públicas, abertas a qualquer pessoa.',
        dicas: [
            'Os links ficam no pé da tela de entrar e das demais telas de acesso; o portal dos seus clientes mostra o link da política de privacidade.',
            'Cada texto mostra no topo a versão e a data em que passou a valer.',
            'Quem cria a empresa e quem entra na equipe por convite marca que leu e aceita os dois textos; o Acordu guarda a versão aceita e a data.',
            'Quando sai uma versão nova de um dos textos, um aviso no topo das telas traz o link para ela até você marcar "Ciente". O aviso não impede o uso.',
            'Pela LGPD, a sua empresa é a controladora dos dados dos seus clientes, e o Acordu é o operador: pedidos dos seus clientes sobre os dados deles são respondidos pela sua empresa.',
            textoDoFornecedor(
                'Dúvidas sobre os textos ou sobre os seus dados: fale com {{a fornecedor}} pelo endereço que aparece neles.',
            ),
        ],
    },
    {
        id: 'papeis',
        titulo: 'Papéis e permissões',
        grupo: 'conceitos',
        permissoes: [],
        resumo: 'O papel define o que cada pessoa vê e faz. Este manual também mostra só o que o seu papel alcança.',
        dicas: [
            'Dono: tudo. A empresa sempre tem ao menos um.',
            'Membro: o trabalho do dia a dia, sem gestão de contratos, configurações, equipe e auditoria.',
            'Leitor: só consulta.',
            'Papéis sob medida combinam as permissões que você escolher.',
            'Mudança de papel vale a partir do próximo acesso da pessoa.',
        ],
    },
]
