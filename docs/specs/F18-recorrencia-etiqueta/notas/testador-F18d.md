# Notas do testador — F18d

Parecer: aprovado com ressalvas.

Cobertura: F18-47 a F18-51, F18-53 e F18-54 já tinham teste que verifica o "então" (contrato do apontamento, avulso, congelamento, extrato do portal). O cronômetro tem teste (F18-47). Verde: unitários (7), integração do `ConsultasContratoTests` (13) e funcionais da classe (14).

Testes escritos (em `Api.FunctionalTests/HorasRecorrenciaPorEtiquetaTests.cs`):
- `Registrar_ContratoEncerradoRetroativoNaVigenciaEOutroNaDataDoApontamento_CadaDataComOSeu`: retroativo dentro da vigência do ENCERRADO consome o encerrado; data depois, o novo.
- `Registrar_ContratoDoTipoSuspensoEOutroDoMesmoTipoAtivo_ConsomeOAtivo`: suspenso nunca consome.
- `Registrar_OutraEmpresaComContratoDoTipo_NaoConsomeContratoAlheio`: isolamento por tenant ponta a ponta.
- `Extrato_ContatoDoOutroCliente_SoAsHorasDeleENotFoundNoContratoAlheio`: o outro lado do isolamento por cliente (45 min, 404 no contrato do A).
- `Extrato_SessaoDeLink_403`: não havia teste da sessão de link no extrato do portal (os de 403 existentes são de contato sem conta ou de outras rotas); agora há.

Spec: coluna Teste ampliada nos cenários F18-47, 48, 50 e 53. `conferir-specs` ok.

Ressalvas para a descrição do PR:
- O cronômetro só é testado no caso feliz (contrato aberto desde 2026, relógio da fixture); suspenso/fora da vigência passam pelo mesmo `NovoAsync` e estão cobertos no apontamento manual.
- Fora do escopo, só anotado: apontamento faturável nasce visível ao cliente mesmo em tarefa não visível (e o cronômetro sem descrição usa o título da tarefa), como o desenvolvedor registrou; sem teste.
