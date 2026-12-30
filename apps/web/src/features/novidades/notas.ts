import { textoDoFornecedor } from '@/shared/config/fornecedor'

/**
 * Notas de versão (marco do manual, M4): escritas à mão, em linguagem de quem usa, no mesmo PR da mudança visível
 * (convenções §4). Até o lançamento, cada nota é identificada pela data; depois do 1.0, pela versão (1.1, 1.2…).
 * `publico`: "equipe" aparece em Novidades; "cliente", no guia do portal. Mais recente primeiro.
 */
export interface NotaVersao {
    data: string
    versao?: string
    publico: 'equipe' | 'cliente'
    titulo: string
    itens: string[]
}

export const NOTAS: NotaVersao[] = [
    {
        data: '2026-12-30',
        publico: 'equipe',
        titulo: 'Anonimize um contato quando ele pedir',
        itens: [
            'Um contato pediu a exclusão dos dados dele (LGPD)? Na ficha do cliente, em "Contatos e portal", "Anonimizar" apaga o nome, o e-mail, o telefone e o cargo e corta o acesso ao portal. Não tem volta.',
            'É diferente de "Inativar", que tira o acesso e os avisos, mas guarda os dados e dá para desfazer.',
            'O histórico do trabalho continua, com "Contato removido" e um número no lugar do nome. O que está escrito nas mensagens e os anexos não mudam.',
            'Antes de confirmar, a janela mostra as solicitações em aberto do contato, os e-mails dele na triagem e os outros clientes da sua empresa com o mesmo e-mail.',
        ],
    },
    {
        data: '2026-12-29',
        publico: 'equipe',
        titulo: 'Importe clientes e contatos de uma planilha',
        itens: [
            'Em Clientes, "Importar" traz a sua carteira de uma vez: baixe o modelo, preencha na planilha, salve em CSV e escolha o arquivo. Os contatos entram do mesmo jeito, num segundo arquivo.',
            'Antes de gravar, uma prévia mostra o que é novo, o que já existe e o que tem erro. Só entram os novos, e só depois de você confirmar.',
            'As linhas com erro podem ser baixadas, com o motivo em cada uma, para corrigir e enviar de novo.',
        ],
    },
    {
        data: '2026-12-25',
        publico: 'equipe',
        titulo: 'Sua conta mais segura',
        itens: [
            'Em Minha conta, no menu com o seu nome, dá para trocar a senha informando a atual. As outras sessões da sua conta são encerradas, e você recebe um e-mail avisando.',
            'Também dá para trocar o e-mail com que você entra: a troca só vale depois que você abrir o link que chega no e-mail novo, e o atual recebe um aviso.',
            '"Sessões abertas" mostra os navegadores em que a sua conta está aberta. Não reconheceu um? Encerre só ele ou todas as outras sessões de uma vez.',
            'O segundo fator é opcional: com ele ligado, a entrada pede, além da senha, um código de um aplicativo autenticador no celular. Ao ligar, guarde os códigos de recuperação: são eles que deixam você entrar se perder o aparelho.',
        ],
    },
    {
        data: '2026-12-25',
        publico: 'cliente',
        titulo: 'Minha conta no portal',
        itens: [
            'No menu com o seu nome, "Minha conta" troca a sua senha, mostra os navegadores em que a sua conta está aberta e encerra os que você não reconhecer.',
            'Se quiser, ligue o segundo fator: além da senha, a entrada passa a pedir um código de um aplicativo autenticador no seu celular.',
        ],
    },
    {
        data: '2026-12-23',
        publico: 'equipe',
        titulo: 'Concluídos e pausados legíveis na agenda',
        itens: [
            'Na linha do tempo e na lista por dia da agenda, as tarefas concluídas e as solicitações pausadas não ficam mais apagadas: o texto aparece com o mesmo contraste dos outros itens. A concluída leva um ✓ no começo e a borda verde; a pausada começa com "pausado". No Plano da semana, "pausado" aparece nas solicitações; as tarefas seguem como antes.',
        ],
    },
    {
        data: '2026-12-22',
        publico: 'equipe',
        titulo: 'O fundo acompanha o couro',
        itens: [
            'Ao escolher o couro Conhaque ou Bordô, no menu com o seu nome, o fundo da tela e dos cartões também ganha um tom leve do couro, no tema claro e no escuro. O Café continua como antes.',
        ],
    },
    {
        data: '2026-12-22',
        publico: 'equipe',
        titulo: 'Fila por prioridade',
        itens: [
            'Na fila, ordenar por Prioridade segue a gravidade: Urgente, Alta, Média e Baixa (ou o inverso no crescente). Antes seguia a ordem alfabética, então os links salvos com essa ordem passam a abrir assim.',
        ],
    },
    {
        data: '2026-12-22',
        publico: 'equipe',
        titulo: 'Listas em tabela e gráficos',
        itens: [
            'Solicitações, Clientes, Contratos, Projetos, Recorrências e a Auditoria (em Configurações) viraram tabelas: clique no cabeçalho de uma coluna para ordenar (o primeiro clique ordena, o segundo inverte e o terceiro volta à ordem de sempre). A ordem vale para a lista inteira, de todas as páginas, e fica no endereço.',
            'O funil no cabeçalho filtra pela coluna (o responsável, a prioridade, o prazo, o cliente, a etiqueta, o período…). Os links salvos com filtros continuam abrindo a lista filtrada, e "Limpar filtros" tira todos de uma vez.',
            '"Colunas" mostra ou esconde as colunas de cada lista; a escolha vale só para você e só neste navegador, e "Restaurar colunas" volta ao padrão.',
            '"Exportar CSV" baixa a lista inteira, com os filtros, a ordem e as colunas que você não escondeu em "Colunas", num arquivo que o Excel abre. Até 10.000 linhas: acima disso, filtre antes.',
            'No Panorama, as horas do período e o consumo dos contratos viraram gráficos; na página do contrato, um gráfico mostra a evolução do consumo nos últimos 12 meses. Clique numa barra para abrir o cliente, o contrato ou o mês, e use "Ver os números" para ler os mesmos números em texto.',
            'Tudo funciona também só pelo teclado: dentro da tabela, as setas andam pelos cabeçalhos, pelos filtros e pelas linhas.',
        ],
    },
    {
        data: '2026-12-17',
        publico: 'equipe',
        titulo: 'Recorrência por etiqueta',
        itens: [
            'Uma recorrência pode valer para todos os clientes com uma etiqueta: em "Nova recorrência", escolha "Clientes com uma etiqueta". Em cada data sai uma tarefa para cada cliente ativo com a etiqueta naquele dia; quem ganha a etiqueta passa a receber, quem a perde deixa de receber.',
            'Cada tarefa fica com o responsável do cliente (sem ele, com o da recorrência), e as horas consomem o contrato do tipo escolhido de cada cliente; sem contrato do tipo, ficam avulsas.',
            'O detalhe mostra os clientes no alvo hoje e as tarefas geradas em cada data, com filtro por cliente. Na lista, na agenda e no Panorama, a etiqueta aparece no lugar do cliente.',
        ],
    },
    {
        data: '2026-12-12',
        publico: 'equipe',
        titulo: 'Entrega formal',
        itens: [
            'Ao responder ao cliente, marque "Entrega formal" no arquivo que é a entrega, ou use "Marcar como entrega" num arquivo já enviado. O selo "Entrega" mostra se o cliente já abriu o arquivo pelo portal ou pelo link da solicitação, quando e quem; "Leituras" mostra cada contato que abriu.',
            'Quando um contato abre uma entrega pela primeira vez, quem marcou e o responsável recebem um aviso no sino e por e-mail (categoria "Entregas" em Minha conta).',
            'Na fila de solicitações, o filtro "Entrega não lida" mostra as que ainda têm uma entrega que nenhum contato abriu.',
        ],
    },
    {
        data: '2026-12-12',
        publico: 'cliente',
        titulo: 'Entregas da equipe',
        itens: [
            'Na conversa, os arquivos de entrega da equipe têm o selo "Entrega": quando você abre um deles, a empresa que atende você fica sabendo.',
            'Na hora de aprovar, as entregas da solicitação aparecem juntas, para você abrir e conferir. Não é preciso abri-las para aprovar.',
        ],
    },
    {
        data: '2026-12-09',
        publico: 'equipe',
        titulo: 'Relatório de horas',
        itens: [
            'A tela "Relatório de horas" entrou no menu, em Acompanhamento, para quem vê as horas: escolha o período e veja as horas da equipe por pessoa, por cliente ou por contrato, com o faturável e o não faturável.',
            'Agrupado por contrato, o relatório compara o consumido com o contratado de cada mês (ou com o saldo do banco de horas) e destaca os contratos que passaram.',
            '"Exportar CSV" baixa o mesmo relatório para abrir numa planilha. No Panorama, "Ver relatório", no bloco de horas, abre o relatório do mesmo período.',
        ],
    },
    {
        data: '2026-12-07',
        publico: 'equipe',
        titulo: 'Solicitações por e-mail',
        itens: [
            'Cada empresa tem um endereço de entrada por e-mail, em Configurações › Empresa, com o botão "Copiar". Toda a equipe vê o endereço; quem gerencia as configurações liga o recebimento.',
            'Com o recebimento ligado, o e-mail de um contato abre uma solicitação com número, e a resposta dele a um aviso entra na conversa, marcada com o canal "E-mail".',
            'Na Triagem, clique no assunto para abrir o e-mail e decidir: converter em solicitação (com o cliente e o contato escolhidos, ou cadastrando o remetente como contato), juntar a uma solicitação aberta ou descartar. Sem tratamento, o e-mail é apagado em 30 dias.',
        ],
    },
    {
        data: '2026-12-04',
        publico: 'equipe',
        titulo: 'Triagem dos e-mails',
        itens: [
            'A tela "Triagem" entrou no menu, em Atendimento, para quem pode abrir solicitações. Ela reúne os e-mails que chegam ao endereço da empresa sem dar para saber de que cliente são.',
        ],
    },
    {
        data: '2026-11-26',
        publico: 'equipe',
        titulo: 'Por onde chegou cada mensagem',
        itens: [
            'Na conversa da solicitação, cada mensagem mostra por onde chegou: "Acordu", quando é da equipe, ou "Portal", quando o cliente escreveu pelo portal. As mensagens antigas também.',
        ],
    },
    {
        data: '2026-11-26',
        publico: 'cliente',
        titulo: 'Na conversa, por onde chegou cada mensagem',
        itens: [
            'Na conversa, cada mensagem mostra por onde chegou: "Acordu", quando é da equipe, ou "Portal", quando você escreveu por aqui.',
        ],
    },
    {
        data: '2026-11-25',
        publico: 'equipe',
        titulo: 'Falar no WhatsApp com o cliente',
        itens: [
            'Na ficha do cliente, ao lado do telefone do cliente e de cada contato, "WhatsApp" abre a conversa numa aba nova. O Acordu não envia nem guarda a mensagem, e o atalho funciona mesmo com a empresa só leitura.',
        ],
    },
    {
        data: '2026-11-25',
        publico: 'equipe',
        titulo: 'Só leitura mais clara nos painéis',
        itens: [
            'Com a empresa só leitura, além dos botões, ficam indisponíveis os menus ⋯ do quadro e do plano da semana, o arrastar, os campos do painel que salvam ao mudar (responsável, prazo, estimativa, checklist) e as ações de texto como "Convidar para o portal", "Editar" e "Excluir". Cada um explica o motivo, sem precisar tentar.',
            'Seguir itens, o sino, as suas preferências e Minha conta continuam funcionando.',
        ],
    },
    {
        data: '2026-11-24',
        publico: 'equipe',
        titulo: 'Dados de exemplo para conhecer o Acordu',
        itens: [
            'Na empresa em teste que ainda não tem dados, o Hoje oferece carregar clientes, contratos, solicitações, tarefas e horas de exemplo, todos fictícios, para ver as telas funcionando. Nenhum e-mail é enviado.',
            'Os clientes de exemplo aparecem com a marca "exemplo". Quando quiser começar com os seus dados, apague os exemplos no Hoje: sai tudo o que é deles, e o que você cadastrou fica.',
        ],
    },
    {
        data: '2026-11-24',
        publico: 'equipe',
        titulo: 'Cadastro por convite e lista de espera',
        itens: [
            textoDoFornecedor(
                'Enquanto o cadastro de empresas novas for só por convite, a tela de cadastro mostra a lista de espera: quem quer usar o Acordu deixa os dados, e {{a fornecedor}} convida.',
            ),
            'O link do convite abre o cadastro com o e-mail convidado, que não dá para trocar.',
        ],
    },
    {
        data: '2026-11-18',
        publico: 'equipe',
        titulo: 'Aceite dos termos de uso e da política de privacidade',
        itens: [
            'O cadastro da empresa e a entrada na equipe por convite pedem que você marque que leu e aceita os termos de uso e a política de privacidade, com os links para as duas páginas.',
            'Quando um dos textos ganhar uma versão nova, um aviso no topo das telas traz o link para ela até você marcar "Ciente". Dá para continuar usando normalmente.',
        ],
    },
    {
        data: '2026-11-18',
        publico: 'equipe',
        titulo: 'Avisos por e-mail sobre o teste',
        itens: [
            'Os Donos recebem um e-mail 7 dias e 1 dia antes do fim do teste, outro no dia em que a empresa fica só leitura, com a data em que os dados serão apagados, e um último 7 dias antes de apagar. Cada e-mail diz com quem falar para ativar a conta.',
        ],
    },
    {
        data: '2026-11-16',
        publico: 'equipe',
        titulo: 'CPF ou CNPJ no cadastro',
        itens: [
            textoDoFornecedor(
                'O cadastro de uma empresa nova pede o CPF ou CNPJ de quem contrata. Cada documento tem um período de teste; para um novo teste com o mesmo documento, fale com {{a fornecedor}}.',
            ),
        ],
    },
    {
        data: '2026-11-16',
        publico: 'equipe',
        titulo: 'Termos de uso e política de privacidade',
        itens: [
            'Os termos de uso e a política de privacidade do Acordu agora têm páginas próprias, com a versão e a data de vigência, e links no pé da tela de entrar.',
        ],
    },
    {
        data: '2026-11-16',
        publico: 'cliente',
        titulo: 'Política de privacidade',
        itens: ['O pé do portal tem o link para a política de privacidade do Acordu.'],
    },
    {
        data: '2026-11-16',
        publico: 'equipe',
        titulo: 'Período de teste e conta só leitura',
        itens: [
            'Configurações › Empresa mostra a situação da conta: em teste (com a data do fim), ativa ou só leitura.',
            'Nos últimos 7 dias do teste, uma faixa no topo das telas mostra quantos dias faltam e com quem falar para ativar a conta.',
            'Se o teste acabar sem ativação, a empresa fica só leitura: tudo continua visível, mas os botões de criar e mudar ficam indisponíveis, e a faixa diz até quando os dados ficam guardados.',
        ],
    },
    {
        data: '2026-11-10',
        publico: 'equipe',
        titulo: 'Sugerir melhoria',
        itens: [
            'No menu com o seu nome, "Sugerir melhoria" manda uma ideia direto para a equipe do Acordu. Quem lê vê o nome da empresa, não o seu nome nem o seu e-mail.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Acordu como aplicativo',
        itens: [
            'Dá para instalar o Acordu no computador e no celular, com ícone próprio: no Chrome ou no Edge, use "Instalar o Acordu" no menu com o seu nome; no iPhone, Compartilhar > "Adicionar à Tela de Início".',
            'No Android (instalado ou no Chrome), o Acordu também mostra as notificações do sistema.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Cronômetro esquecido',
        itens: [
            'O cronômetro que ficou ligado depois do expediente (ou por mais de 10 horas) aparece em destaque com "Ficou ligado?", e parar já sugere a duração até o fim do expediente.',
            'Você também recebe um aviso no sino e por e-mail, uma vez. O e-mail pode ser desligado em Minha conta.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Lembrete do cronômetro',
        itens: [
            'Em Minha conta > Neste navegador, ligue o "Lembrete do cronômetro": no expediente da empresa, o Acordu avisa quando nenhum cronômetro está rodando há 15, 30 ou 60 minutos.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Avisos como notificação do sistema',
        itens: [
            'Em Minha conta > Neste navegador, ligue as notificações: os avisos do sino aparecem como pop-up do Windows (ou do sistema que você usa) enquanto o Acordu estiver aberto, mesmo minimizado.',
            'Clicar na notificação traz o Acordu para a frente e abre o item.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Cronômetro ajustável',
        itens: [
            'Esqueceu de iniciar o cronômetro? "Começou antes?", no painel da tarefa, começa a contar a partir do horário informado, de até 12 horas atrás.',
            'Ao parar, a duração vem preenchida e pode ser ajustada antes de apontar. O apontamento sai no dia em que o cronômetro começou.',
            'Na janela de nova tarefa, "Iniciar o cronômetro" já começa a contar na tarefa criada.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Projeto a partir da solicitação',
        itens: [
            'No detalhe da solicitação, "Criar projeto" abre o projeto novo com o cliente, o contrato e o título dela, e leva as tarefas abertas para o projeto.',
            'Concluir ou cancelar um projeto oferece fazer o mesmo com as tarefas abertas dele, e concluir a última tarefa sugere concluir o projeto.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Tarefa muda de projeto',
        itens: [
            'No painel da tarefa, o campo Projeto leva a tarefa para um projeto em andamento do mesmo cliente, troca de projeto ou tira do projeto. O aviso tem "Desfazer".',
            'As horas já apontadas vão junto para o progresso do projeto novo e continuam no contrato em que foram lançadas.',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Solicitação e tarefas andam juntas',
        itens: [
            'Ao resolver uma solicitação, as tarefas que ainda estão abertas aparecem na janela e podem ser concluídas junto. Ao cancelar, podem ser canceladas junto.',
            'Concluiu a última tarefa de uma solicitação? O aviso oferece "Resolver" na hora.',
            'Criar uma tarefa numa solicitação ou iniciar o cronômetro já mostra que o trabalho começou: a solicitação sai de "Aberta" e a tarefa vai para "Fazendo".',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'equipe',
        titulo: 'Solicitação encerrada é encerrada',
        itens: [
            'Solicitação fechada ou cancelada não recebe mais resposta ao cliente nem anexo. A nota interna continua, para registros como "o cliente ligou agradecendo".',
        ],
    },
    {
        data: '2026-11-09',
        publico: 'cliente',
        titulo: 'Assunto novo, solicitação nova',
        itens: ['Uma solicitação encerrada não recebe mais mensagens: para continuar, abra uma nova solicitação.'],
    },
    {
        data: '2026-11-06',
        publico: 'equipe',
        titulo: 'Responder ao cliente ficou mais direto',
        itens: [
            'Na conversa da solicitação, "Resposta ao cliente" agora vem marcada. A nota interna continua a um clique, com fundo diferente e o botão "Salvar nota interna".',
            '"Enviar e aguardar o cliente" responde e já põe a solicitação esperando o retorno, numa ação só. O cliente recebe um único e-mail.',
            'A primeira resposta ao cliente tira a solicitação de "Aberta" sozinha.',
        ],
    },
    {
        data: '2026-11-05',
        publico: 'equipe',
        titulo: '"Horas" agora é "Horas trabalhadas"',
        itens: ['A tela dos apontamentos da semana mudou de nome no menu: Horas trabalhadas. O conteúdo é o mesmo.'],
    },
    {
        data: '2026-11-05',
        publico: 'equipe',
        titulo: 'Cliente pelo CNPJ, mais certeiro',
        itens: [
            'No cadastro do cliente, CPF ou CNPJ agora é o primeiro campo: digite o CNPJ e o resto se preenche.',
            'Para empresário individual (MEI), os dados abertos da Receita não trazem rua nem telefone: o Acordu usa CEP, bairro e cidade e completa a rua pelo CEP.',
            'O e-mail não vem nos dados abertos da Receita; preencha à mão.',
        ],
    },
    {
        data: '2026-11-05',
        publico: 'equipe',
        titulo: 'Menu na ordem de uso',
        itens: [
            'A barra lateral agora segue a ordem do trabalho, em grupos: Hoje e Agenda; Cadastros (Clientes e Contratos); Atendimento (Solicitações, Tarefas, Projetos e Recorrências); Acompanhamento (Horas e Panorama); e, no fim, Configurações, Novidades e Ajuda.',
        ],
    },
    {
        data: '2026-11-04',
        publico: 'equipe',
        titulo: 'Ver a senha enquanto digita',
        itens: [
            'Os campos de senha (entrar, criar conta, nova senha e aceite de convite) ganharam o botão de olho para mostrar o que foi digitado. A senha começa oculta.',
        ],
    },
    {
        data: '2026-11-04',
        publico: 'cliente',
        titulo: 'Mostrar a senha no portal',
        itens: ['Ao entrar ou aceitar o convite do portal, o botão de olho mostra a senha que você digitou.'],
    },
    {
        data: '2026-11-04',
        publico: 'equipe',
        titulo: 'Cliente pelo CNPJ',
        itens: [
            'Ao digitar o CNPJ de um cliente, o Acordu busca os dados abertos da Receita e preenche o que estiver vazio: nome, razão social, endereço, telefone e e-mail. O que você já digitou não muda.',
            'Se a empresa estiver baixada, inapta, suspensa ou nula na Receita, aparece um aviso. Dá para salvar mesmo assim.',
            'Telefone e e-mail da Receita costumam ser do escritório de contabilidade: confira antes de salvar.',
        ],
    },
    {
        data: '2026-11-04',
        publico: 'equipe',
        titulo: 'CNPJ com letras',
        itens: [
            'O cadastro do cliente aceita o novo CNPJ com letras (como 12.ABC.345/01DE-35), e a busca da lista também o encontra.',
            'CPF ou CNPJ com dígito errado agora aparece como inválido já no campo, antes de salvar.',
        ],
    },
    {
        data: '2026-10-23',
        publico: 'equipe',
        titulo: 'Escolha o couro',
        itens: [
            'Além do Café, agora dá para usar os couros Conhaque e Bordô, no claro e no escuro. A escolha fica no menu com o seu nome e vale só para você, neste navegador.',
        ],
    },
    {
        data: '2026-10-23',
        publico: 'equipe',
        titulo: 'Primeiros passos no Hoje',
        itens: [
            'Para quem configura a empresa, o Hoje mostra os primeiros passos com o progresso: o que já foi feito (empresa, calendário, equipe, clientes, contratos, portal, solicitações, tarefas e recorrências) e o que falta.',
            'O cartão some quando tudo estiver feito, ou com "Dispensar".',
            'E-mails com acento antes do @ (como "joão@…") agora são recusados no cadastro, nos contatos e nos convites: as mensagens para esses endereços não chegavam.',
        ],
    },
    {
        data: '2026-10-23',
        publico: 'equipe',
        titulo: 'Manual, novidades e entregas no portal',
        itens: [
            'Ajuda: o manual do Acordu dentro do sistema, com a explicação de cada tela, os primeiros passos e imagens das telas.',
            'O botão "?" no topo de cada tela abre a parte do manual que fala dela.',
            'Novidades: esta tela, com o que muda a cada atualização. Um ponto no menu avisa quando há algo novo.',
            'No Hoje, o bloco "Novidades" passou a se chamar "Avisos": são os mesmos avisos do sino.',
            'Portal: a entrega esperando aprovação agora aparece para o cliente em "Esperando você", e não mais em "Concluídas".',
            'Portal: o cliente ganhou uma Ajuda com um guia curto de como usar.',
        ],
    },
    {
        data: '2026-10-23',
        publico: 'cliente',
        titulo: 'Ajuda no portal',
        itens: [
            'Ajuda: um guia curto de como abrir, acompanhar e aprovar as suas solicitações.',
            'Entregas para aprovar agora ficam em "Esperando você", junto com o que espera a sua resposta.',
        ],
    },
]

export const notasDo = (publico: NotaVersao['publico']) => NOTAS.filter((n) => n.publico === publico)

/** "23 de outubro de 2026". */
export const dataDaNota = (data: string) =>
    new Intl.DateTimeFormat('pt-BR', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' }).format(
        new Date(`${data}T12:00:00Z`),
    )
