// Garantias da fábrica pela ferramenta (docs/processo.md §8; spec do P1, P1-20; ADR 0018: plugin preso e fabrica.json).
// Rodar: node --test scripts/conferir-fabrica.test.mjs
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const raiz = fileURLToPath(new URL('..', import.meta.url));
const ler = (caminho) => readFileSync(raiz + caminho, 'utf8');

test('P1-20: settings nega merge, force push, push na main, reset --hard, rebase e apagar branch', () => {
    const { deny, ask } = JSON.parse(ler('.claude/settings.json')).permissions;
    for (const regra of [
        'Bash(gh pr merge:*)',
        'Bash(git push --force:*)',
        'Bash(git push -f:*)',
        'Bash(git push --force-with-lease:*)',
        'Bash(git push origin main:*)',
        'Bash(git reset --hard:*)',
        'Bash(git rebase:*)',
        'Bash(git branch -D:*)',
        'Bash(git push origin HEAD:main:*)',
        'Bash(git push --delete:*)',
        'Bash(git push origin --delete:*)',
        'Bash(gh api -X PUT repos/*/pulls/*/merge*)',
        'Bash(gh api --method PUT repos/*/pulls/*/merge*)',
    ]) {
        assert.ok(deny.includes(regra), `falta negar ${regra}`);
    }
    for (const regra of ['Bash(gh workflow run deploy.yml:*)', 'Bash(gh workflow run backup.yml:*)']) {
        assert.ok(ask.includes(regra), `falta pedir confirmação em ${regra}`);
    }
});

test('as regras com curinga no meio não usam o sufixo :* (senão o Claude Code as lê como prefixo literal e nunca casam)', () => {
    const { deny, ask } = JSON.parse(ler('.claude/settings.json')).permissions;
    for (const regra of [...deny, ...ask]) {
        const miolo = regra.slice(regra.indexOf('(') + 1, -1);
        if (miolo.endsWith(':*')) assert.ok(!miolo.slice(0, -2).includes('*'), regra);
    }
});

test('ADR 0018: a fábrica vem do plugin, com o marketplace preso numa tag de versão', () => {
    const settings = JSON.parse(ler('.claude/settings.json'));
    const fonte = settings.extraKnownMarketplaces?.['fabrica-agentica']?.source;
    assert.equal(fonte?.source, 'github');
    assert.equal(fonte?.repo, 'dansantxs/fabrica-agentica');
    // Preso na tag da versão (o plugin.json da tag tem a mesma versão). O `claude plugin install` reescreve o settings e
    // tira um `sha`, então a tag é o que fica.
    assert.match(fonte?.ref ?? '', /^v\d+\.\d+\.\d+$/, 'o marketplace fica preso numa tag vX.Y.Z');
    assert.equal(settings.enabledPlugins?.['fabrica@fabrica-agentica'], true);
    // Os agentes e comandos locais saíram: a fonte é o plugin (um só lugar).
    assert.ok(!existsSync(raiz + '.claude/agents'), '.claude/agents não deve voltar');
    assert.ok(!existsSync(raiz + '.claude/commands'), '.claude/commands não deve voltar');
});

test('ADR 0018: o .claude/fabrica.json aponta para arquivos que existem', () => {
    const config = JSON.parse(ler('.claude/fabrica.json'));
    assert.equal(config.decisor, 'Daniel');
    for (const caminho of [
        config.regrasDoProjeto,
        config.processo,
        config.estado,
        config.estrategia,
        config.specs,
        config.templates,
        config.requisitos,
        config.adrs,
        config.convencoes.codigo,
        config.convencoes.commit,
        config.convencoes.pr,
        config.deploy.documento,
        `.github/workflows/${config.deploy.workflow}`,
        ...config.documentos.filter((d) => !d.includes('*')),
    ]) {
        assert.ok(existsSync(raiz + caminho), `${caminho} não existe`);
    }
    for (const modelo of ['spec.md', 'design.md', 'estado.json']) assert.ok(existsSync(`${raiz}${config.templates}/${modelo}`), modelo);
    // Os marcos legados são os mesmos que a CI usa (scripts/conferir-specs.mjs).
    const legados = ler('scripts/conferir-specs.mjs').match(/new Set\(\[([^\]]*)\]\)/)[1].match(/F\d+/g);
    assert.deepEqual(config.marcosLegados, legados);
    // A check que o /fabrica:deploy confere é a do ci.yml.
    assert.match(ler('.github/workflows/ci.yml'), new RegExp(`name: ${config.deploy.checkCi}\\s`));
});

test('F14-121: o deploy normaliza TEXTOS_LEGAIS_PUBLICADOS uma vez e leva o mesmo valor à API e ao build do SPA', () => {
    const deploy = ler('.github/workflows/deploy.yml').replace(/\r\n/g, '\n');
    // O passo que normaliza tem id, e o valor sai dele para a API (arquivo de variáveis) e para o passo do SPA.
    assert.match(deploy, /- name: Variáveis da API\n\s+id: variaveis\n/);
    assert.match(deploy, /textos = os\.environ\.get\("TEXTOS_LEGAIS_PUBLICADOS", ""\)\.strip\(\)\.lower\(\) or "false"/);
    assert.match(deploy, /if textos not in \("true", "false"\):\n\s+faltam\.append\("TEXTOS_LEGAIS_PUBLICADOS/);
    assert.match(deploy, /variaveis\["TextosLegais__Publicados"\] = textos\n/);
    assert.match(deploy, /saida\.write\("textos_legais_publicados=" \+ textos \+ "[\\]n"\)/);
    // A normalização e a conferência vêm antes de qualquer publicação (o passo que para o deploy é o das variáveis).
    assert.ok(deploy.indexOf('TEXTOS_LEGAIS_PUBLICADOS (variável inválida') < deploy.indexOf('- name: SPA (Pages)'));
    // O SPA lê a saída do passo, nunca a variável do repositório direto (não pode divergir da API).
    const linhas = deploy.split('\n').filter((l) => l.includes('VITE_TEXTOS_LEGAIS_PUBLICADOS:'));
    assert.equal(linhas.length, 1);
    assert.match(linhas[0], /\$\{\{ steps\.variaveis\.outputs\.textos_legais_publicados \}\}/);
    assert.doesNotMatch(linhas[0], /vars\./);
    // O passo do SPA vem depois do passo que escreve a saída.
    assert.ok(deploy.indexOf('- name: Variáveis da API') < deploy.indexOf('- name: SPA (build)'));
});

test('F14n (design do F14, D11): o deploy exige CADASTRO_MODO, convite ou aberto, antes de publicar, e o leva à API', () => {
    const deploy = ler('.github/workflows/deploy.yml').replace(/\r\n/g, '\n');
    assert.match(deploy, /CADASTRO_MODO: \$\{\{ vars\.CADASTRO_MODO \}\}/);
    assert.match(deploy, /modo_cadastro = os\.environ\.get\("CADASTRO_MODO", ""\)\.strip\(\)\.lower\(\)\n/);
    // Sem a variável o modo fica vazio e cai na recusa: nenhum padrão abre ou fecha o cadastro em silêncio.
    assert.match(deploy, /if modo_cadastro not in \("convite", "aberto"\):\n\s+faltam\.append\("CADASTRO_MODO/);
    assert.match(deploy, /variaveis\["Cadastro__Modo"\] = modo_cadastro\n/);
    assert.ok(deploy.indexOf('CADASTRO_MODO (variável obrigatória') < deploy.indexOf('- name: Nova revisão'));
});

test('F15b (design do F15, D2): o deploy exige EMAIL_ENTRADA_DOMINIO, um nome de domínio, antes de publicar, e o leva à API', () => {
    const deploy = ler('.github/workflows/deploy.yml').replace(/\r\n/g, '\n');
    assert.match(deploy, /EMAIL_ENTRADA_DOMINIO: \$\{\{ vars\.EMAIL_ENTRADA_DOMINIO \}\}/);
    assert.match(deploy, /dominio_entrada = os\.environ\.get\("EMAIL_ENTRADA_DOMINIO", ""\)\.strip\(\)\.lower\(\)\n/);
    // Sem a variável o domínio fica vazio, não casa o formato e cai na recusa.
    assert.match(deploy, /if not re\.fullmatch\(.*dominio_entrada\).*:\n\s+faltam\.append\("EMAIL_ENTRADA_DOMINIO/);
    assert.match(deploy, /variaveis\["EmailEntrada__Dominio"\] = dominio_entrada\n/);
    assert.ok(deploy.indexOf('EMAIL_ENTRADA_DOMINIO (variável obrigatória') < deploy.indexOf('- name: Nova revisão'));
});

test('F15d (design do F15, D5): o mesmo API_EMAIL_ENTRADA_TOKEN vai à API e ao Worker da entrada, opcional com aviso', () => {
    const deploy = ler('.github/workflows/deploy.yml').replace(/\r\n/g, '\n');
    assert.match(deploy, /EmailEntrada__Token: \$\{\{ secrets\.API_EMAIL_ENTRADA_TOKEN \}\}/);
    assert.match(deploy, /TOKEN_ENTRADA: \$\{\{ secrets\.API_EMAIL_ENTRADA_TOKEN \}\}/);
    // Opcional: não está entre as obrigatórias, vai à API quando existe e, sem ele, o deploy avisa que a rota responde 404.
    assert.match(deploy, /avisos = webhooks \+ \[[^\]]*"EmailEntrada__Token"[^\]]*\]/);
    assert.doesNotMatch(deploy.match(/obrigatorias = \[[^\]]*\]/)[0], /EmailEntrada__Token/);
    assert.match(deploy, /::warning::Sem API_EMAIL_ENTRADA_TOKEN: a rota de entrada por e-mail responde 404/);
    // O Worker sobe depois da borda (chama a API por ela) e, como a vigia, não segura o deploy.
    const passo = deploy.indexOf('- name: Worker da entrada por e-mail');
    assert.ok(passo > deploy.indexOf('- name: Worker da borda'));
    assert.match(deploy.slice(passo, passo + 400), /continue-on-error: true\n\s+working-directory: infra\/cloudflare\/email-entrada/);
    assert.match(deploy, /wrangler secret put TOKEN_ENTRADA/);
});

test('F15d: o Worker da entrada por e-mail roda na CI como os outros Workers', () => {
    const ci = ler('.github/workflows/ci.yml');
    assert.match(ci, /worker: \[api-borda, vigia, email-entrada\]/);
    assert.match(ler('scripts/ci-local.sh'), /for worker in api-borda vigia email-entrada; do/);
});
