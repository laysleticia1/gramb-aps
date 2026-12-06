# Conformidade documentação × código

Conferência de 06/12/2026 entre o Documento de Arquitetura v1.0 e o código da branch `feat/painel-e-faltas`. As
seções conferidas são a 5.2 (fronteiras), a 5.3 (controles), a 5.4 (entidades) e a 7.1 (rastreabilidade). Serve de
base para atualizar a rastreabilidade 7.1 e reexportar a Arquitetura (V26).
Legenda: ✅ igual à Arquitetura · ⚠️ divergência registrada (código da divergência entre parênteses, ver
`PLANO_IMPLEMENTACAO.md` §4).

## 1. Casos de uso × classes de projeto

Os nomes de método vêm do código. Os arquivos estão em `api/Gramb.Application` (Services), em
`api/Gramb.Api/Controladores.cs` (Controllers) e em `web/src/pages` (páginas).

| UC | Página (Arq. 5.2) | Controller | Service | Sequência | Situação |
|---|---|---|---|---|---|
| UC01 | PainelPage ✅ | PainelController ✅ | PainelService.Consultar ✅ | S01 | ✅ |
| UC02 | FiltrosDoPainelPage → componente `Filtros` nas páginas do painel ⚠️ (aceita) | PainelController ✅ | PainelService.Recorte ✅ | S02 | ✅ |
| UC03 | DetalhamentoPage ✅ | PainelController ✅ | PainelService.Historico ✅ | S03 | ✅ |
| UC04 | ScoreEDiagnosticoPage ✅ | DiagnosticoController ✅ | DiagnosticoService ✅ | S04 | ✅ |
| UC05 | MovimentacaoDaFilaPage ✅ | PainelController ✅ | PainelService.MediasFila ✅ | S05 | ✅ |
| UC06 | LimiaresPage ✅ | LimiarController ✅ | LimiarService ✅ | S06 | ✅ |
| UC07 | AlertasPage ✅ | AlertaController ✅ | AlertaService (+ job do Temporizador) ✅ | S07 | ✅ |
| UC08 | ExportacaoPage ✅ | ExportacaoController ✅ | ExportacaoService + IExportador (ExportadorPdf, ExportadorPlanilha) ✅ | S08 | ✅ |
| UC09 | sem tela → IntegracaoPage ⚠️ (V08) | IntegracaoController ⚠️ (V08) | CargaCmceService ✅ + IntegracaoService | S09 | ✅ |
| UC10 | UsuariosPage ✅ | UsuarioController ✅ | UsuarioService ✅ | S10 | ✅ |
| UC11 | OfertaTerritorialPage ✅ | PainelController ✅ | PainelService.OfertaTerritorial ✅ | S11 | ✅ |
| UC12 | PerdasPage ✅ | PainelController ✅ | PainelService.Perdas ✅ | S12 | ✅ |
| UC13 | ProjecaoDaFilaPage ✅ | PainelController ✅ | PainelService.Consultar (prazo, crescimento) ✅ | S13 | ✅ |
| UC14 | LoginPage ✅ | AutenticacaoController ✅ | AutenticacaoService ✅ | S14 | ✅ |
| UC15 | ElaboracaoDeAgendaPage ✅ | AgendaController ✅ | AgendaService.Elaborar ✅ | S15 | ✅ |
| UC16 | AtualizacaoDeAgendaPage ✅ | AgendaController ✅ | AgendaService.Alterar ✅ | S16 | ✅ |
| UC17 | ConferenciaDeAgendasPage ✅ | AgendaController ✅ | AgendaService.Aceitar/Devolver ✅ | S17 | ✅ |
| UC18 | AlteracoesDeAgendaPage ✅ | AgendaController ✅ | AgendaService.AprovarAlteracoes/DevolverAlteracoes ✅ (+ aviso ao Gestor GRAMB quando as cotas passam da oferta, V27 resolvida) | S18 | ✅ |
| UC19 | LiberacaoDeCotasPage ✅ | CotaController ✅ | CotaService.Liberar ✅ | S19 | ✅ |
| UC20 | DistribuicaoDeCotasPage ✅ | CotaController ✅ | CotaService.Distribuir ✅ | S20 | ✅ |
| UC21 | ConsultaDeCotasPage ✅ | CotaController ✅ | CotaService.Listar ✅ | S21 (novo) | ✅ |
| UC22 | RemanejamentoPage ✅ | CotaController ✅ | CotaService.Remanejar/Sugerir ✅ | S22 (novo) | ✅ |
| UC23 | SolicitacaoPage ✅ | SolicitacaoController ✅ | SolicitacaoService.Criar/BuscarPaciente/CadastrarPaciente ✅ | S23 (novo) | ✅ |
| UC24 | AjusteDeSolicitacaoPage ✅ | SolicitacaoController ✅ | SolicitacaoService.Ajustar ✅ | S24 (novo) | ✅ |
| UC25 | AvaliacaoPage ✅ | AvaliacaoController ✅ | AvaliacaoService.Pendentes/HistoricoPaciente ✅ | S25 (novo) | ✅ |
| UC26–UC28 | DecisaoPage → incorporada à AvaliacaoPage ⚠️ (aceita) | AvaliacaoController ✅ | AvaliacaoService.Decidir (+ FilaService no UC26) ✅ | S26–S28 (novos) | ✅ |
| UC29 | FilaDePacientesPage ✅ | FilaController ✅ (agora devolve DTO) | FilaService.Listar/Resumo ✅ | S29 (novo) | ✅ |
| UC30 | sem tela ✅ | — ✅ | FilaService, chamado por Avaliacao/MarcacaoService ✅ | S30 (novo) | ✅ |
| UC31 | MarcacaoPage ✅ | MarcacaoController ✅ | MarcacaoService.Marcar + FilaService + ComprovanteService ✅ | S31 (novo) | ✅ |
| UC32 | ComprovantePage ✅ | ComprovanteController ✅ | ComprovanteService ✅ | S32 (novo) | ✅ |
| UC33 | DesmarcacaoPage ✅ | MarcacaoController ✅ | MarcacaoService.Desmarcar/DevolverAFila ✅ | S33 (novo) | ✅ |
| UC34 | RealocacaoPage ✅ | RealocacaoController ⚠️ (Arq.: MarcacaoController) | MarcacaoService.Realocar ✅ | S34 (novo) | ✅ |
| UC35 | AtendimentoPage ✅ | AtendimentoController ✅ | AtendimentoService.Listar/Registrar/RegistrarLote ✅ | S35 (novo) | ✅ |
| UC36 | AtendimentoPage ✅ | AtendimentoController ✅ | AtendimentoService.Registrar/RegistrarFaltasAutomaticas/CorrigirFalta ✅ | S36 (novo) | ✅ |

**Fronteiras fora da Arquitetura 5.2:**
- `AvisosPage` com `NotificacaoController` (V07);
- `AgendasPage`, a consulta de vagas ofertadas (V23).

## 2. Entidades × Arquitetura 5.4

| Entidade | Situação |
|---|---|
| Agenda, Vaga, Cota, Solicitacao, Paciente, HistoricoEstado, EntradaFila, Agendamento, Atendimento, Indicador, Limiar, Alerta, Carga, Usuario, ItemAgendamento, Auditoria | ✅ (com `IRepositorio` genérico no lugar de um repositório por entidade, divergência aceita) |
| Geres, Municipio, UnidadeExecutante, Perfil | ⚠️ textuais e enum, com catálogo fictício em `ReferenciaDemo` (V01) |
| Inconsistencia (UC09), Notificacao (UC15, UC18, UC22, UC26–UC28, UC34), AlteracaoAgenda (UC16/UC18), OutboxSync | ⚠️ fora da 5.4 (V06, V07, V05; OutboxSync está na 5.1) |
| Enums da 5.5 | StatusAgenda e SituacaoVaga ✅; StatusSolicitacao = `Estado`, StatusAgendamento = `SituacaoMarcacao`, StatusAtendimento = `Compareceu` ⚠️ (V02) |

## 3. Decisões arquiteturais

| AD | Onde está no código | Situação |
|---|---|---|
| AD01 Monólito modular | 4 projetos (Domain, Application, Infrastructure, Api) mais a SPA | ✅ |
| AD02 SPA React + REST | `web/src`, cliente único `api()` e `baixar()` | ✅ |
| AD03 PostgreSQL e concorrência otimista | `Version` em Vaga, Cota e Agenda; `CHECK` de saldo; transação na realocação | ✅ |
| AD04 CmceGateway + Outbox | marcar, desmarcar, registrarAgenda e atualizarAgenda; reprocesso automático e manual | ✅ |
| AD05 JWT em cookie, 30 min | `SessaoToken`; conta inativa ou alterada perde a sessão | ✅ (V15) |
| AD06 EscopoPolicy nos Services | indicadores, filtros, cotas e fila; cada Service chama `Exigir` | ✅ |
| AD07 Auditoria na mesma transação | `AuditoriaService` com valor anterior e novo | ✅ |
| AD08 ParametroService | seção `Parametros` do `appsettings.json` e tabela `limiares` | ✅ |
| AD09 Indicadores na carga | `CargaCmceService` grava `Indicador` por competência; o painel só lê | ✅ |
| AD10 AgendadorJobs = Temporizador | carga na janela, alertas, falta em 48 h, Outbox | ✅ (no projeto Api, V20) |
| AD11 Exportação só com agregados | QuestPDF e ClosedXML; teste confirma ausência de dado de paciente | ✅ |
| AD12 Alertas só no sistema | `Alerta` e `Notificacao`, sem e-mail nem SMS | ✅ |

**V27 (resolvida em 06/12/2026).** Quando o UC18 aprova cancelamentos que deixam a soma das cotas das Geres acima da
nova oferta, `AgendaService.AprovarAlteracoes` cria uma `Notificacao` para o Gestor GRAMB com item, oferta atual e
excedente. Nenhuma cota é alterada e a RN07 não muda. A oferta e a soma das cotas vêm de `RegrasDeOferta`, a mesma
definição usada pelo `CotaService` no UC19.

## 4. Diagramas de sequência

- **S01–S20:** já existiam como figuras na Arquitetura (p.24–43). Os nomes de classe batem com o código, salvo as divergências acima.
- **S21–S36:** novos em `docs/diagramas/sequencia/S21_UC21.puml` … `S36_UC36.puml`, gerados a partir do código
  implementado. Cada um traz os fluxos A e E e as divergências [validar] na legenda. É preciso renderizar com PlantUML
  e inserir na Arquitetura v1.1.
