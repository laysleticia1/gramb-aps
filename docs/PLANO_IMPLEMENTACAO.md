# Plano de implementação — entrega final do protótipo GRAMB

Versão 1.0 · 05/12/2026 · entrega em 07/12/2026.

Este plano lista o que falta em cada caso de uso parcial ou pendente, com os fluxos A*/E*, RF e RN do Documento Mestre
v1.2, as decisões AD01–AD12 do Documento de Arquitetura v1.0 e o estado do código em `docs/STATUS_IMPLEMENTACAO.md`.
Também traz a ordem de execução, os pacotes novos, as divergências que o grupo precisa decidir (**[validar]**), a divisão
do trabalho e o progresso, atualizado a cada entrega.

Legenda: **Camadas** D = Domain · A = Application · I = Infrastructure (EF/migração/gateway) · API = Controllers e
validadores · W = web. **Esforço** (uma pessoa): P ≤ 1 dia · M = 2 a 3 dias · G ≥ 4 dias.
**Mig.** = precisa de migração nova (nome `UCxx<Nome>`, convenção do grupo).

## 0. Meta para a entrega de segunda, 07/12/2026

**Contexto:** Mozart implementa quase tudo, e há cerca de 1,5 dia útil (sábado à noite, domingo e segunda de manhã).
**Meta mínima: 16 dos 30 UCs (mais da metade)**, priorizando painel e faltas. São os UCs do próprio Mozart, quase
todos de leitura, e dividem uma base única (`Indicador` por competência). Agendas, cotas, realocação, usuários e carga
completa ficam na **meta estendida** e continuam como Parcial ou Pendente no STATUS, com as lacunas descritas.

**É viável, mas apertado.** Funciona porque 11 dos 16 UCs leem a mesma base: depois que `Indicador` e as regras
RN01–RN04 existirem, cada UC é um endpoint fino mais uma página. O maior risco é a única migração e a exportação
(pacotes novos). Por isso os blocos seguem a ordem que chega a 15 UCs o quanto antes.

**Quando um UC conta como concluído:** fluxo básico mais os fluxos A e E da especificação, com teste e STATUS
atualizado. Se faltar algum A ou E, o UC fica "Parcial" no STATUS, sem maquiar.

| Bloco | Quando | Entregas | UCs acumulados |
|---|---|---|---|
| B1 Base | sábado à noite | **F0 enxuta**: `ParametroService` e `appsettings.json` (faixas RN02, 48 h, desatualização, Outbox); **uma única migração** `UC01PainelIndicadores` com `Indicador` por competência (Demanda, Entradas, Saidas, Score, Faixa, Diagnostico), `limiares`, `alertas`, `Atendimento.Automatico/Motivo` e `OutboxSync.Situacao/UltimoErro`; regras RN01–RN04 em `Indicador` com testes xUnit; carga calculando por competência; simulador com 6 meses fictícios e uma segunda Geres e unidade fictícias | 0 |
| B2 Painel núcleo | domingo de manhã | UC01, UC02 (`EscopoPolicy.ValidarFiltro`), UC13, UC11, UC04, UC06 | 6 |
| B3 Operação | domingo à tarde | UC35 (marcações do dia, lote), UC36 (job de 48 h e correção), UC31 (sincronização na tela), UC21 (filtros), UC25 (E1 e filtros) | 11 |
| B4 Histórico | domingo à noite | UC03, UC05, UC12 | 14 |
| B5 Alertas e exportação | segunda de manhã | UC07 (job após a carga), UC08 (QuestPDF e ClosedXML) | **16** |
| B6 Fechamento | segunda | build, testes, `node tests/fluxo.mjs` (rodado por você), STATUS, Progresso, divergências registradas | — |

**Meta estendida (só se sobrar tempo, nesta ordem):**
1. UC29;
2. UC10;
3. UC09 parcial (campos da `Carga` e reprocesso manual do Outbox);
4. UC19 e UC20;
5. demais.

**Diagramas S21–S36:** são texto PlantUML e podem ser feitos em paralelo por outro integrante (sugestão: Ryan).
Para os UCs ainda não implementados, o diagrama segue o fluxo do Documento Mestre e a divergência fica registrada.

**Decisões [validar] que travam a meta** (seção 4). Sem resposta, uso a proposta da tabela:
- V03: corrigir falta automática;
- V10: demanda mensal;
- V11: histórico fictício;
- V16: alerta lido;
- V17: faixa dos limiares;
- V21: Outbox "Falhou".

## 1. UCs parciais e pendentes

### Fase 1: agendas e cotas (UC15–UC22)

| UC | Estado | O que falta | Camadas | Mig. | Depende de | Esf. |
|---|---|---|---|---|---|---|
| UC15 Elaborar agenda | Parcial | A agenda só nasce da carga. Falta: operador da UE escolhe competência e item e informa vagas por data e horário (RF25). Validação de duplicidade e de data dentro da competência, indicando a linha (E1). Envio com status "enviada", autor e data e hora (RF26), e aviso à Central. A1 copiar o mês anterior. A2 rascunho. E2 falha mantém rascunho. RN12. Página `ElaboracaoDeAgendaPage`. | D A I API W | Sim: `StatusAgenda`, `SituacaoVaga`, autor e envio em `Agenda` | F0 (catálogo territorial, Notificacao) | G |
| UC16 Atualizar agenda | Pendente | Incluir, alterar ou cancelar vagas de agenda enviada ou aceita, com motivo obrigatório (E1). RF27 pede motivo, autor, data e valores antes e depois. Listar marcações afetadas e pedir confirmação (A3); sem confirmação nada muda. A1 sem impacto. A2 inclusão aumenta saldo. E2. Sinaliza a Central (UC18). `AtualizacaoDeAgendaPage`. | D A I API W | Sim: `AlteracaoAgenda` **[validar]** | UC15, UC17 | G |
| UC17 Registrar agenda na regulação | Parcial | A Central lista agendas "enviadas" por unidade e competência, confere e aceita. Aceitar cria as vagas disponíveis (RF28) e registra no CMCE via Outbox; com o CMCE fora, fica "aceita, pendente de sincronização" (E1, P-C01). A1 devolver com motivo. E2 tudo numa transação. `ConferenciaDeAgendasPage`. | D A I API W | Sim (a mesma do UC15) | UC15, F0 (Outbox generalizado) | M |
| UC18 Registrar atualizações das agendas | Pendente | A Central lista alterações pendentes com motivo e pacientes afetados. Aprovar atualiza as vagas e sincroniza o CMCE (E1 pendente) e envia os afetados ao UC34 (RF29). A1 devolver com motivo. A2 sem afetados. E2 conflito de edição pede nova conferência (`Version` em `Agenda`, RNF13, EX05). `AlteracoesDeAgendaPage`. | D A I API W | Sim: `Version` em `Agenda` | UC16 | M |
| UC19 Liberar cotas às Geres | Parcial | Hoje a cota regional é fictícia, criada pela carga. Falta: Gestor GRAMB define a cota de cada Geres por item e competência (RF30). RN07: soma ≤ oferta, e o excesso é mostrado (E1). A1 base do período anterior. A2 rascunho sem mexer nos saldos oficiais. Auditoria (RNF11). E2. `LiberacaoDeCotasPage`. | D A I API W | Sim: `Cota.Situacao` (Rascunho/Vigente) | UC17 (oferta aceita), F0 | M |
| UC20 Distribuir cotas aos municípios | Parcial | Gestor Geres reparte a cota da sua Geres entre os municípios, vendo a demanda de cada um (RF31, RF16). RN07: soma ≤ cota da Geres (E1). Município de outra Geres é recusado (E2). A1, A2, E3. Auditoria. `DistribuicaoDeCotasPage`. | D A API W | Não (usa a do UC19) | UC19 | M |
| UC21 Consultar cotas | Parcial | Filtros de competência e território na tela (passo 4, RF32). Trocar o `switch` de perfil do `CotaService` pela `EscopoPolicy` (AD06). DTO no lugar de objeto anônimo. E1 vazio. E2 aviso com a data da última sincronização. | A API W | Não | UC19, UC20 | P |
| UC22 Remanejar vagas disponíveis | Pendente | Gestor GRAMB transfere saldo não usado entre Geres ou entre municípios (RF33). RN07: total preservado e origem nunca negativa (E1). Justificativa obrigatória (E3). Auditoria com antes e depois. Notifica os gestores das Geres envolvidas. A1: Geres sugere e GRAMB aprova (P-C12) **[validar]**. Concorrência por `Version` em `Cota`. `RemanejamentoPage`. | D A API W | Não (se a sugestão virar Notificacao) | UC19, UC20, F0 | M |

### Fase 2: marcação, realocação e faltas (UC33–UC36)

| UC | Estado | O que falta | Camadas | Mig. | Depende de | Esf. |
|---|---|---|---|---|---|---|
| UC33 Desmarcar agendamento | Parcial | A1: a desmarcação pode vir de alteração de agenda (UC34). Registrar origem e motivo no agendamento. E1 marcação já atendida é impedida (conferir e testar). E2 pendente de sincronização. RN10. | D A I | Sim: `Agendamento.Origem` e `Motivo` | UC34 | P |
| UC34 Realocar pacientes | Pendente | `MarcacaoService.Realocar` e `RealocacaoPage`. Lista de afetados vinda do UC18. Sugestão de vagas equivalentes por item e proximidade. Validação de cota (RN07) e de disponibilidade. Encerra a marcação antiga, reabre a vaga (RN10), cria a nova, ajusta cota e saldo, grava Outbox. Novos comprovantes e aviso à secretaria (RF46). A1 devolver à fila (UC33/UC30). E1 recarrega sugestões. E2 pendente de sincronização (P-C01). Nenhum paciente com duas marcações ativas. | D A I API W | Sim (situação "realocada" ou origem) | UC18, UC31, UC33 | G |
| UC35 Registrar atendimento | Parcial | Passo 1: marcações do dia, com filtro por data. A1 registro em lote. E1 duplicidade (o índice único já existe, falta mensagem). E2 não perder o formulário. Atualizar indicadores. Estender `fluxo.mjs` até o atendimento. | A API W tests | Não | — | P |
| UC36 Registrar não comparecimento | Parcial | A1 motivo da ausência. **A2 falta automática 48 h após o horário** sem registro (RN11, P-C11, AD10), feita por job no `AgendadorJobs` com prazo lido do `ParametroService` (AD08) e autor "Temporizador". Correção posterior pela unidade **[validar RN06]**. Histórico. E1 já realizada é impedida. RF48. | D A I API W | Sim: `Atendimento.Automatico`, `Motivo` | UC35, F0 (Parametro) | M |

### Fase 3: painel, limiares, score, alertas e exportação (UC01–UC08, UC11–UC13)

| UC | Estado | O que falta | Camadas | Mig. | Depende de | Esf. |
|---|---|---|---|---|---|---|
| UC01 Visualizar painel geral | Parcial | RF01 pede as cinco medidas (falta lista total e demanda mensal) e totais iguais à soma das linhas. RF02: cobertura e pressão da fila. Score e faixa na linha (RN02). E1 nova tentativa. E3 sem carga. A2 atalhos para UC02, UC03, UC04 e UC08. **Indicador passa a ser por competência**, base da série histórica (AD09). | D A I API W | Sim: `Indicador` + Competencia, Demanda, Entradas, Saidas, Score, Faixa, Diagnostico | F0 | M |
| UC02 Filtrar painel | Parcial | Filtros de Geres e de período (RF05). A1 limpar. A2 interseção. E1 estado vazio. E2 filtro fora do escopo é bloqueado e registrado (`EscopoPolicy.ValidarFiltro`, RF16, EX01). | A API W | Não | UC01 | P |
| UC03 Detalhar especialidade | Pendente | `DetalhamentoPage`: histórico mensal de oferta, fila e perdas em ordem cronológica (RF06, RF02, RN01). A1 trocar período. E1 sem histórico. E2 retorno seguro ao painel. | A API W | Não | UC01 (série) | M |
| UC04 Consultar score e diagnóstico | Pendente | `DiagnosticoService`, `DiagnosticoController`, `ScoreEDiagnosticoPage`. Score = fila ÷ demanda mensal (RN02, P-C03). Faixas verde, amarela, laranja e vermelha lidas do `ParametroService` (RF07, AD08). Diagnóstico pela tabela da RN03 com o `Limiar` vigente (RF08). A1 score indisponível sem inventar classe. E1 sem diagnóstico fictício. Regras em métodos de `Indicador` (Domain). | D A I API W | Sim (junto com UC01 e UC06) | UC01, UC06 | M |
| UC05 Consultar médias da fila | Pendente | `MovimentacaoDaFilaPage`. Médias mensais de entradas (autorizadas) e saídas (marcadas, realizadas, faltas) por item e período (RF10, RN01). A1 Geres só a região. A2 recalcular ao mudar período. E1 falha na carga. E2 sem média fictícia. | D A API W | Não (usa a do UC01) | UC01 | M |
| UC06 Configurar limiares | Pendente | Entidade `Limiar`, `LimiarService`, `LimiarController`, `LimiaresPage`, só para Gestor GRAMB. Valida formato e faixa permitida (E1, RN03) **[validar a faixa]**. A1 cancelar. A2 restaurar 70% e 1,30. E2 mantém os anteriores. Auditoria com antes e depois (RNF11, RF11). Reclassifica o diagnóstico ao gravar. | D A I API W | Sim: `limiares` | F0 (Auditoria) | M |
| UC07 Alertar especialidades críticas | Pendente | Entidade `Alerta`, `AlertaService`, `AlertaController`, `AlertasPage`. Job após cada carga (AD10). Crítico = faixa vermelha ou Vazio Assistencial (RN04). Um alerta por ciclo de carga, sem duplicar (RF12). Lido quando aberto (A1, P-C05). A2 sem alertas. E1 classificação indisponível. E2 nova tentativa. Destaque no painel. Só no sistema (AD12). Escopo Geres. | D A I API W | Sim: `alertas` | UC04, UC09 | M |
| UC08 Exportar painel | Pendente | `ExportacaoService`, `IExportador` (Application) com `ExportadorPdf` (QuestPDF) e `ExportadorPlanilha` (ClosedXML) na Infrastructure (AD11). `ExportacaoController` devolve arquivo. Leva filtros, escopo e data da última carga, **só agregados, nenhum campo de paciente** (RF13, RF16, RNF04, D10). A1 PDF, A2 planilha. E1 sem dados não gera arquivo. E2 erro com nova tentativa. Download pelo `http.ts`. | A I API W | Não | UC01, UC02 | M |
| UC11 Consultar oferta por Geres e unidade | Parcial | `OfertaTerritorialPage`: lista total e oferta por Geres (RF03), depois por unidade, com soma das unidades = Geres (RF04). A1 Geres só a sua. E1. Depende de catálogo com mais de uma Geres e unidade. | A API W | Não | F0 (catálogo), UC01 | P |
| UC12 Consultar perdas primária e secundária | Parcial | `PerdasPage`: perdas por especialidade, Geres, unidade e período (RF18, RF19, RN01). A1 alternar e filtrar. E1 limitação dos dados. E2 avisar unidades sem registro de atendimento (RN11). | A API W | Não | UC01, UC36 | M |
| UC13 Consultar prazo e vagas livres | Parcial | `ProjecaoDaFilaPage` (RF09, RF20, RN01): crescimento = demanda − oferta; meses para zerar = fila ÷ vagas livres; prazo realista = fila ÷ (oferta − demanda) só se oferta > demanda. A1 "oferta insuficiente". E1 "não aplicável". | D A API W | Não | UC01 (demanda) | P |

### Fase 4: integração e usuários (UC09, UC10, UC31)

| UC | Estado | O que falta | Camadas | Mig. | Depende de | Esf. |
|---|---|---|---|---|---|---|
| UC09 Importar dados do CMCE | Parcial | `Carga` passa a ter início, fim, resultado, volume e causa da falha (RF23). Validação de estrutura e campos (passo 3). P-C09: erro de estrutura rejeita a carga inteira; registros inválidos são isolados e listados, e o resto entra (A2, E2). Relatório de inconsistências. A1 reprocessamento manual pelo Administrador. E1 CMCE fora: registra falha, mantém a última carga válida e avisa o Administrador (EX04). E3 falha ao gravar não conclui a carga. Janela de madrugada configurável (P-C02, RF14). Simulador com registros inválidos configuráveis. Reprocesso manual do Outbox (Arquitetura R02). Tela do Administrador **[validar]**. | D A I API W | Sim: `Carga` + `Inconsistencia`; `OutboxSync.Situacao` | F0 | G |
| UC10 Gerenciar usuários e perfis | Pendente | `UsuarioService`, `UsuarioController`, `UsuariosPage`. Listar, cadastrar, editar e inativar com confirmação (A1). Usuário inativo não autentica (RF17, fecha UC14 E2). Vínculo territorial conforme o perfil (A2, P-C09) **[validar]**. E1 login duplicado ou dado inválido. E2. Auditoria (RNF11). Senha inicial **[validar]**. | D A I API W | Sim: `Usuario` + Nome, Ativo | F0 | M |
| UC31 Realizar marcação | Parcial | Mostrar o estado de sincronização (pendente, sincronizado ou falhou) na marcação e no comprovante (E3, RNF07). E1 cota esgotada sugere remanejamento (UC22). E2 recarregar vagas após conflito (EX05). | A API W | Não (usa `OutboxSync.Situacao`) | F0, UC22 | P |

### Fase 5: regulação, completar parciais (UC23–UC25, UC29)

| UC | Estado | O que falta | Camadas | Mig. | Depende de | Esf. |
|---|---|---|---|---|---|---|
| UC23 Realizar solicitação | Parcial | Passos 1 e 2: buscar o paciente por CNS ou CPF **fictícios** **[validar formato]**. A1 cadastro com dados mínimos. E1 indicar o campo. E3 nada gravado. Registrar a consulta a dado pessoal (RNF14). RF34, RN06. | D A I API W | Sim: `Paciente` + Cns, Cpf | — | M |
| UC24 Ajustar solicitação | Parcial | Passo 3 "anexa a informação pedida" como complemento textual **[validar]**. Revisar também outros campos (RF35). Mostrar o motivo do retorno. E1 pendência não resolvida (já existe, falta teste). RN09. | D A I API W | Sim: `Solicitacao.Complemento` | UC23 | M |
| UC25 Avaliar solicitação | Parcial | Ordenação por prioridade e tempo (RF36). Filtros por item e prioridade. Mostrar o complemento. A1 histórico do paciente. E1 decidida por outro regulador: mensagem e recarga (o token em `Estado` já existe; falta a mensagem). | A API W | Não | UC24 | P |
| UC29 Consultar fila de pacientes | Parcial | Filtros por item, prioridade e território (passo 4). Paginação (RNF15). Tempo de espera (RF40). Escopo: SMS só o município (RF16). A1 o Gestor vê só totais e tempo médio, sem dados pessoais (D10). `FilaController` deve devolver DTO, não `EntradaFila`. | A API W | Não | — | M |

**Ajustes em UCs marcados "Implementado"**, encontrados na conferência e incluídos na Fase 5:
- UC14 E2: conta inativa (depende do UC10).
- UC26: o médico define a prioridade (passo 1); A1 observação ao agendador; aviso à secretaria (passo 4).
- UC27 e UC28: aviso à secretaria.
- UC32: endereço e orientações da unidade (RF44); E1 emitir com aviso se faltar dado da unidade.

## 2. Fases em ordem de dependência

```
F0 Fundações ──┬─> F1 Agendas e cotas ──> F2 Realocação e faltas ──┐
               ├─> F3 Painel (UC01 primeiro) ───────────────────────┼─> F6 Diagramas S21–S36 e conformidade
               ├─> F4 Integração e usuários ────────────────────────┤
               └─> F5 Regulação (independente) ─────────────────────┘
```

A ordem sugerida (1 → 6) foi mantida, mas com 4 pessoas **F1, F3 e F5 podem andar em paralelo depois da F0**.
F2 espera F1 (UC34 precisa do UC18). UC07 precisa do ciclo de carga do UC09 (F4); dá para começar com a carga atual
e ajustar depois.

**F0, Fundações transversais.** Não é um UC, mas F1–F4 dependem dela. Esforço M. Uma migração.
1. `ParametroService` (AD08) com seção `Parametros` num `appsettings.json` sem segredos. Guarda faixas da RN02,
   prazo de 48 h da falta (P-C11), limite de desatualização (P-C06), tentativas do Outbox (R02) e janela da carga
   (P-C02). Remove os números fixos listados no inventário.
2. `Auditoria` ganha `Novo` e `Motivo`, para registrar antes e depois e justificativa (RNF11, RF33).
3. Entidade `Notificacao` e `NotificacaoService`, só dentro do sistema (AD12), com área de avisos na web. Atende UC15,
   UC22, UC26–UC28, UC34 e UC09 E1.
4. `OutboxSync` generalizado: `Tipo` e `AlvoId` no lugar de `AgendamentoId`, mais `Situacao` (Pendente, Enviado,
   Falhou) e `UltimoErro`. `ICmceClient.Receber` aceita registrar e atualizar agenda (UC17, UC18, UC34).
5. Catálogo territorial fictício em `ReferenciaDemo`: 2 Geres, 4 municípios, 3 unidades com endereço fictício. Continua
   texto, que é a divergência aceita.
6. `EscopoPolicy` completa: Geres, município, unidade e `ValidarFiltro`, com registro da tentativa negada (EX01).
7. Repositório falso em memória para os testes xUnit de Services.

**F1** UC15 → UC17 → UC16 → UC18 → UC19 → UC20 → UC21 → UC22.
**F2** UC35 → UC36 (job de 48 h) → UC33 (origem) → UC34.
**F3** UC01 (Indicador por competência) → UC02 → UC06 → UC04 → UC03 → UC05 → UC11 → UC12 → UC13 → UC07 → UC08.
**F4** UC09 (carga, inconsistências, reprocesso) → UC10 → UC31 (sincronização na tela).
**F5** UC23 → UC24 → UC25 → UC29, depois os ajustes de UC14, UC26–UC28 e UC32.
**F6** S21–S36 em PlantUML (`docs/diagramas/sequencia/S21_UC21.puml`, um arquivo por UC),
conferência documentação × código dos 36 UCs, atualização do STATUS e da rastreabilidade 7.1.
S23–S30 e S32 já descrevem código pronto e **podem começar já**.

**Regra para migrações em paralelo:** o EF tem um único `GrambDbModelSnapshot`. Duas pessoas criando migração ao mesmo
tempo geram conflito. Só uma migração por vez: atualize do repositório, crie, faça o commit e avise o grupo.

## 3. Pacotes novos

| Pacote | Projeto | Justificativa |
|---|---|---|
| **QuestPDF** (versão estável para net8.0, exata no csproj) | `Gramb.Infrastructure` | AD11 e pilha 3.3 da Arquitetura: `ExportadorPdf` do UC08. Licença Community, gratuita para uso acadêmico; declarar `QuestPDF.Settings.License = LicenseType.Community` no `Program.cs`. |
| **ClosedXML** (versão estável, exata no csproj) | `Gramb.Infrastructure` | AD11 e pilha 3.3: `ExportadorPlanilha` (.xlsx) do UC08. Licença MIT. |
| **Microsoft.Extensions.TimeProvider.Testing** 8.x | `Gramb.Tests` | AD10 e AD08: o `FakeTimeProvider` avança o relógio nos testes das 48 h (UC36), da desatualização (RN05) e do Outbox, sem esperar tempo real. O código já usa `TimeProvider`. |
| **npm: nenhum** | `web` | Histórico (UC03, UC05) em tabela com barras em SVG ou CSS. Evita dependência e mantém o `npm audit` limpo (AD02, RNF09). Uma biblioteca de gráficos só se o grupo quiser **[validar]**. |

Não é preciso EF InMemory nem SQLite: os Services usam `IRepositorio.Consultar<T>()` (`IQueryable`), e uma lista em
memória serve nos testes.

## 4. Divergências documentação × código para o grupo decidir

| # | Divergência | Proposta |
|---|---|---|
| V01 | Arquitetura 5.4 tem entidades e tabelas `Geres`, `Municipio`, `UnidadeExecutante`, `Perfil`; o código usa texto (`ReferenciaDemo`) e enum. Já é divergência aceita, mas UC11, UC19, UC20 e UC22 precisam de mais de uma Geres e município. | **[validar]** Manter texto e ampliar o catálogo fictício (F0-5). Registrar na Arquitetura. |
| V02 | Arquitetura 5.5 prevê `StatusSolicitacao`, `StatusAgendamento`, `StatusAgenda`, `SituacaoVaga`, `StatusAtendimento`; o código tem `Estado` e `SituacaoMarcacao`. | **[validar]** Criar os enums novos com os nomes da Arquitetura. Renomear os dois existentes, o que não pede migração (gravados como inteiro). |
| V03 | A RN06 diz que "faltou" é final, mas UC36 A2 e P-C11 permitem a unidade corrigir a falta automática. | **[validar]** Permitir Faltou → Realizada só se a falta foi automática e dentro de um prazo configurável. Ajustar o texto da RN06. |
| V04 | UC16 A2 diz que incluir vagas aumenta o saldo, mas pelo UC18 uma alteração devolvida não muda as vagas. Quando a alteração passa a valer? | **[validar]** Só na aprovação do UC18 (coerente com a RN12). |
| V05 | UC16 e UC18 precisam guardar alterações pendentes, mas não há entidade no dicionário 9.1 nem na Arquitetura 5.4. | **[validar]** Criar `AlteracaoAgenda` (tipo, vaga, antes e depois, motivo, autor, status). Incluir no dicionário e na Arquitetura. |
| V06 | `Inconsistencia` aparece nos métodos de `Carga` (Figura A01) mas não no dicionário 9.1 nem na Arquitetura 5.4. | **[validar]** Criar a entidade e registrar nos dois documentos. |
| V07 | O Mestre v1.2 cita a classe `Notificacao` e a Arquitetura cita `NotificacaoService`, mas não existe entidade; AD12 trata só de `Alerta`. | **[validar]** `Notificacao` separada de `Alerta`, as duas só dentro do sistema. |
| V08 | A Arquitetura diz que UC09 é "sem tela", mas RF23 (Administrador consulta o histórico), A1 (reprocessamento manual), o relatório de inconsistências e o reprocesso do Outbox exigem tela. | **[validar]** Criar `IntegracaoPage` e `IntegracaoController`, só para o Administrador. Registrar na Arquitetura 5.2. |
| V09 | A carga simulada cria agendas e cotas sozinha (`CargaCmceService.cs` L18–29), o que conflita com UC15, UC17, UC19 e UC20 manuais. | **[validar]** A carga continua importando catálogo e agendas "aceitas" do CMCE (P-C01) e deixa de criar cotas. Cotas só pelos UC19 e UC20. |
| V10 | O glossário diz que a demanda mensal é "dado do CMCE", e o código não tem demanda nenhuma. | **[validar]** Para meses passados, histórico fictício do simulador; para o mês atual, solicitações recebidas no GRAMB. |
| V11 | Histórico (UC03, UC05) exige série mensal, mas o `Indicador` não tem período. | Indicador por competência; o simulador gera 6 meses fictícios **[validar]**. |
| V12 | O Mestre não tem entidade `Anexo` (UC24 passo 3, UC25). | **[validar]** Complemento textual, sem upload de arquivo (LGPD e escopo). |
| V13 | CNS e CPF (UC23) não existem no código, e a regra é só dado fictício. | **[validar]** Campos com formato que não pode ser real (por exemplo, CPF com dígito verificador inválido). Registrar o acesso. |
| V14 | UC26 está "Implementado", mas o médico não define a prioridade (passo 1), falta A1 (observação) e falta o aviso à secretaria (UC26–UC28 passo 4). | Completar na F5. Atualizar o STATUS. |
| V15 | UC14 está "Implementado", mas E2 (conta inativa) não existe; o JWT não é revogado ao inativar. | Conferir `Ativo` no login e na renovação da sessão **[validar]**. |
| V16 | O alerta "lido" (P-C05) é por gestor ou global? | **[validar]** Global: `LidoEm` e `LidoPor`. |
| V17 | A faixa permitida dos limiares (UC06 E1) não tem números. | **[validar]** Ocupação de 1% a 100%; cobertura de 0,50 a 5,00. |
| V18 | Quais perfis são "estaduais" e não exigem vínculo (UC10 A2)? | **[validar]** Gestor GRAMB, Administrador, Operador da Central e Médico regulador. |
| V19 | Sugestão de remanejamento (UC22 A1, P-C12) não tem entidade. | **[validar]** Notificação ao Gestor GRAMB com os dados da sugestão, que abre a tela já preenchida. |
| V20 | A Arquitetura 7.3 põe `AgendadorJobs` na Infrastructure; o código põe na Api. A carga roda "se não houve hoje", a cada 10 s, e não de madrugada. | Manter na Api (registrar a divergência). Janela da carga via `ParametroService`. |
| V21 | A Arquitetura R02 manda, depois de 3 tentativas, passar ao reprocesso manual; o código abandona o evento sem estado. | `OutboxSync.Situacao = Falhou` e reprocesso manual (F0 e F4). |
| V22 | Convenções §3.1 violadas: `FilaController` devolve entidade; Agenda, Cota, Painel e Catálogo devolvem objeto anônimo; há checagem de tamanho dentro de controllers; `AgendaService` não tem escopo. | Corrigir no UC de cada um, com DTOs e validadores. |
| V23 | `AgendasPage` não existe na Arquitetura 5.2. | Substituir por `ElaboracaoDeAgendaPage` e `ConferenciaDeAgendasPage`. Filtros dentro do Painel e decisão dentro de Avaliações continuam como divergência aceita. |
| V24 | UC32 e RF44 pedem endereço e orientações, mas não há dado de endereço da unidade. | Endereço fictício no catálogo (F0-5). |
| V25 | Referências internas do grupo citavam `Documento_de_Arquitetura___Sistema_GRAMB.pdf`, mas o arquivo real é `Documento de Arquitetura – Sistema GRAMB.pdf`. | Resolvido: usar o nome real do arquivo. |
| V26 | S21–S36 serão PlantUML no repositório, mas o PDF da Arquitetura continua com placeholders. | **[validar]** Quem reexporta a Arquitetura v1.1 com as figuras (sugestão: Caio, na montagem final). |
| V27 | Cancelar vagas no UC18 reduz a oferta, mas não as cotas já liberadas. Com a soma das Geres acima da oferta, o UC19 fica bloqueado até o Gestor Geres reduzir um município (UC20). | **Decidido (06/12/2026):** avisar no UC18. Ao aprovar um cancelamento que deixe a soma das cotas das Geres acima da nova oferta, o sistema cria uma `Notificacao` para o Gestor GRAMB com item, oferta atual e excedente. Não reduz cotas sozinho: cota é decisão do Gestor GRAMB (UC19) e do Gestor Geres (UC20), e uma redução automática mexeria na distribuição sem autor nem auditoria. |

## 5. Divisão sugerida entre os integrantes

**Para 07/12:** Mozart implementa a meta mínima (seção 0). Os outros apoiam no que não disputa o código nem as
migrações:
- **Ryan:** diagramas S21–S36 em PlantUML (`docs/diagramas/sequencia/`).
- **Lays:** confere os fluxos dos UCs 31, 35 e 36 contra a especificação e roda `node tests/fluxo.mjs`.
- **Caio:** revisa o STATUS e as divergências e reexporta a Arquitetura com as figuras S21–S36.

A tabela abaixo é a divisão de longo prazo, caso o trabalho continue depois da entrega. Ela segue a seção 14.5 do
Mestre: Mozart com UC01–UC14 e UC23–UC30; Lays com UC15–UC22 e UC31–UC36; Ryan com diagramas e matriz; Caio com direção
e revisão.

| Integrante | Fases e UCs | Observação |
|---|---|---|
| **Mozart** | F3 completa (UC01–UC08, UC11–UC13); F4 UC09 e UC10; F5 (UC23–UC25, UC29 e ajustes de UC14 e UC26–UC28) | É a maior carga. Sugestão: F5 em paralelo com a F1 da Lays (é independente) e F3 logo depois da F0. Caio apoia na parte de Outbox e carga do UC09. |
| **Lays** | F1 (UC15–UC22); F2 (UC33–UC36); F4 UC31; ajuste do UC32 | Estender `tests/fluxo.mjs` com agenda → cota → marcação → atendimento e falta. |
| **Ryan** | F6: S21–S36 em PlantUML, matriz e rastreabilidade 7.1, conferência de nomes (páginas, controllers, services) × Arquitetura 5.2–5.4 | Começar já por S23–S30 e S32 (código pronto). S21, S22 e S31–S36 depois de F1 e F2, validados com a pessoa responsável pelos UCs. |
| **Caio** | F0 (fundações); coordenação das migrações; revisão de camadas (AD01–AD12, LGPD) a cada fase; STATUS; reexportar a Arquitetura (V26) | F0 é pré-requisito de todos: deve sair primeiro. |

## 6. Progresso

Cada item é marcado quando build, testes e STATUS estiverem em dia. ★ indica a meta mínima de 07/12 (16 UCs).

**Placar da meta: 16 / 16** · Placar geral: **30 / 30** (atualizado em 06/12/2026)

Entrega final de 06/12:
- **Concluídos:** UC22, UC23, UC24, UC15–UC18, UC33 e UC34, mais os ajustes de UC26–UC28 e UC32.
- **Verificação:** 60 testes xUnit passam.
- **Diagramas:** S21–S36 em PlantUML e conferência em `docs/CONFORMIDADE.md`.
- **Migrações novas:**
  - `UC22UC24NotificacoesEPacientes`;
  - `UC15UC18AgendasERealocacao`: renomeia a coluna do Outbox sem perder dados e mantém as agendas existentes como aceitas.
- **Pendente com o usuário:** rodar `node tests/fluxo.mjs` com a API no ar.

Entrega de 06/12:
- **Concluídos:** UC08 (QuestPDF e ClosedXML instalados, sem vulnerabilidades conhecidas), UC29, UC10, UC09, UC19 e UC20.
- **Verificação:** 45 testes xUnit passam.
- **Migrações novas:** `UC10GerenciarUsuarios`, `UC09ImportarDadosCmce` e `UC19LiberarCotas`, revisadas para não perder dados.

Entrega de 05/12 (a meta foi antecipada para o mesmo dia):
- **Concluídos:** 15 UCs da meta. Build e 24 testes xUnit passam.
- **UC08:** código pronto, aguardando a instalação de QuestPDF e ClosedXML.
- **Ainda não executado:** o `tests/fluxo.mjs` (com a API rodando) ficou pendente.
- **Mudanças no plano original:**
  - nenhum pacote de teste foi instalado: o relógio e o repositório falsos foram escritos nos próprios testes;
  - a migração usa `--startup-project api/Gramb.Infrastructure`, porque a Api não referencia o EF Design.

**F0 Fundações**
- [x] ParametroService (AD08)
- [x] Auditoria antes e depois (a justificativa vai no valor novo)
- [x] Notificacao e NotificacaoService
- [x] OutboxSync generalizado (`AlvoId`, `Situacao`, `UltimoErro`)
- [x] Catálogo territorial fictício (2 Geres, 2 unidades com endereço, 3 municípios)
- [x] EscopoPolicy completa (indicadores, filtros, cotas; unidade e município verificados nos Services)
- [x] Repositório falso para testes

**F1 Agendas e cotas**
- [x] UC15 Elaborar agenda
- [x] UC16 Atualizar agenda
- [x] UC17 Registrar agenda na regulação
- [x] UC18 Registrar atualizações das agendas
- [x] UC19 Liberar cotas às Geres
- [x] UC20 Distribuir cotas aos municípios
- [x] ★ UC21 Consultar cotas
- [x] UC22 Remanejar vagas disponíveis

**F2 Marcação, realocação e faltas**
- [x] UC33 Desmarcar agendamento
- [x] UC34 Realocar pacientes
- [x] ★ UC35 Registrar atendimento
- [x] ★ UC36 Registrar não comparecimento

**F3 Painel**
- [x] ★ UC01 Visualizar painel geral
- [x] ★ UC02 Filtrar painel
- [x] ★ UC03 Detalhar especialidade
- [x] ★ UC04 Consultar score e diagnóstico
- [x] ★ UC05 Consultar médias da fila
- [x] ★ UC06 Configurar limiares
- [x] ★ UC07 Alertar especialidades críticas
- [x] ★ UC08 Exportar painel
- [x] ★ UC11 Consultar oferta por Geres e unidade
- [x] ★ UC12 Consultar perdas primária e secundária
- [x] ★ UC13 Consultar prazo e vagas livres

**F4 Integração e usuários**
- [x] UC09 Importar dados do CMCE
- [x] UC10 Gerenciar usuários e perfis
- [x] ★ UC31 Realizar marcação

**F5 Regulação**
- [x] UC23 Realizar solicitação
- [x] UC24 Ajustar solicitação
- [x] ★ UC25 Avaliar solicitação
- [x] UC29 Consultar fila de pacientes
- [x] Ajustes em UC14, UC26, UC27, UC28 e UC32

**F6 Diagramas e conformidade**
- [x] S21 · [x] S22 · [x] S23 · [x] S24 · [x] S25 · [x] S26 · [x] S27 · [x] S28
- [x] S29 · [x] S30 · [x] S31 · [x] S32 · [x] S33 · [x] S34 · [x] S35 · [x] S36 (PlantUML; falta renderizar e inserir no PDF)
- [x] Conferência documentação × código dos 36 UCs (`docs/CONFORMIDADE.md`)
- [x] STATUS final; rastreabilidade pronta em `CONFORMIDADE.md` para levar à Arquitetura 7.1 (V26)

---

## Verificação (a cada UC e a cada fase)

- `dotnet build api/Gramb.Api`, `dotnet test tests/Gramb.Tests`, `npm.cmd --prefix web run build`,
  `npm.cmd --prefix web audit`.
- Migração: revisar o arquivo gerado antes de aplicar e nunca editar as antigas.
- UCs que mexem em vaga, cota, marcação ou desmarcação (F1, F2, UC31): pedir ao usuário para rodar
  `node tests/fluxo.mjs` com banco descartável e API rodando.
- UC08: abrir o PDF e a planilha gerados e conferir que não há campo de paciente (RNF04).
- Fim de fase: revisão de camadas (AD01–AD12, LGPD) e atualização do STATUS e da seção Progresso.
