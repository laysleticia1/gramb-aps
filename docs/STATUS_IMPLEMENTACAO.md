# Status da implementação

A tabela cobre os 36 casos do Documento Mestre. As referências de arquitetura orientaram as dependências entre camadas. O fluxo abaixo usa dados fictícios e o adaptador simulado do CMCE.

Atualização de 06/12/2026 (ver `docs/PLANO_IMPLEMENTACAO.md` e `docs/CONFORMIDADE.md`):
- Os 36 casos de uso estão implementados. Os 30 que estavam parciais ou pendentes foram concluídos, e UC14, UC26–UC28 e UC32 receberam as lacunas encontradas na conferência.
- Build, 60 testes xUnit e build da web passam.
- Diagramas S21–S36 estão em `docs/diagramas/sequencia/`.
- O `tests/fluxo.mjs` foi executado com a API rodando e banco descartável e passou (ver "Verificação de 06/12/2026" abaixo).

## Verificação de 06/12/2026

Executada de fato na branch `feat/painel-e-faltas`, em macOS (Apple Silicon), .NET SDK 8.0.428, Node 26, PostgreSQL 16.16
local num cluster descartável e Docker Desktop 29.10.1. Os comandos foram os do README, com `npm` no lugar de `npm.cmd`.

**Verificado e passando**

| Passo | Resultado |
| --- | --- |
| `dotnet build api/Gramb.Api` | 0 avisos, 0 erros |
| `dotnet test tests/Gramb.Tests` | 60/60 (62/62 depois da V27) |
| `npm --prefix web run build` e `npm --prefix web audit` | build ok; 0 vulnerabilidades |
| Migrações num banco vazio (`gramb_teste`) | as 7 aplicadas (Inicial + as 6 novas); 21 tabelas criadas |
| `node tests/fluxo.mjs` | exit 0 com banco recriado do zero, repetido sobre banco já usado e contra a API do Docker |
| Telas no navegador (Chromium headless via Playwright, com `npm --prefix web run dev`) | as 70 rotas dos 7 perfis abrem sem erro de JS nem HTTP ≥ 400 |
| UC16 → UC18 → UC34 pela tela | a unidade cancela a vaga com paciente, com confirmação A3 e alteração pendente; a Central aprova e o paciente vai para a realocação; a Central realoca; o banco fica com uma única marcação ativa, a antiga desmarcada com origem "Realocação", e o Outbox envia desmarcar, marcar e atualizarAgenda |
| UC19, UC20, UC21, UC22 pela tela | bloqueio da RN07 com o botão desabilitado; rascunho; distribuição; remanejamento entre municípios; sugestão do Gestor Geres e aviso ao Gestor GRAMB |
| UC10 e UC09 pela tela | cadastro de Operador SMS com vínculo e inativação; reprocessamento manual da carga (42 aceitos, 0 isolados) |
| Avisos | avisos de autorização, alteração de agenda, realocação e sugestão chegam ao perfil certo; "marcar como lido" funciona |
| `docker compose up --build` | imagem construída, banco *healthy*, API aplica as 7 migrações e responde em `127.0.0.1:5080` |

**Defeitos encontrados e corrigidos (um commit cada)**

1. UC10: `GET /api/usuarios/opcoes` respondia 500, e cadastrar ou editar usuário com vínculo também falhava, porque o EF Core não traduz `Append`. O `fluxo.mjs` passou a cobrir esse caso.
2. Web: Liberar cotas (UC19) e Distribuir cotas (UC20) desmontavam a página ao escolher a especialidade, porque `useDados` entregava a resposta do caminho anterior.
3. UC22 A1 (V19): a sugestão de remanejamento não era validada. Agora segue as regras do remanejamento e exige origem na Geres do gestor.

**Não verificado**

- Comandos do README no Windows (PowerShell, `npm.cmd`); só macOS.
- Navegador real operado por pessoa. As telas foram verificadas por script em Chromium headless; leitura visual só por screenshots.
- Conteúdo dos arquivos exportados no UC08 (PDF e planilha sem dado de paciente). Só o teste xUnit cobre esse ponto.
- Telas do painel (UC01–UC08, UC11–UC13): abertas sem erro, sem testar cada fluxo A ou E pela interface.
- O front não faz parte do `docker-compose.yml`. Com o Docker, só API e banco foram verificados.
- RNFs de desempenho, disponibilidade, backup e TLS.
- O `fluxo.mjs` não cobre UC16, UC18, UC22 e UC34 nem os avisos; esses casos foram exercitados pelos scripts de navegador, que não estão no repositório.

| Caso | Nome | Estado | Cobertura e lacunas |
| --- | --- | --- | --- |
| UC01 | Visualizar painel geral | Implementado | Lista total, oferta, ocupação, demanda e fila por especialidade com total do recorte (RF01). Cobertura e pressão (RF02), score e faixa (RN02), destaque de especialidade crítica, data da carga (RF15), aviso de desatualização (RN05) e estado sem carga. Inclui nova tentativa (E1) e atalhos para UC02/UC03/UC04/UC08 (A2). |
| UC02 | Filtrar painel | Implementado | Filtros de especialidade, Geres, unidade e competência combinados por interseção. Limpar filtros (A1). Filtro fora do escopo bloqueado com 403 e auditado (E2, RF16). Os filtros ficam na URL e valem para as visões estendidas. |
| UC03 | Detalhar especialidade | Implementado | `DetalhamentoPage` com histórico mensal de oferta, fila, ocupação e perdas em ordem cronológica (RF06). Troca de período (A1), sem histórico (E1) e retorno ao painel (E2). |
| UC04 | Consultar score e diagnóstico | Implementado | `DiagnosticoService`/`ScoreEDiagnosticoPage`. Score = fila ÷ demanda, faixas por parâmetro (RF07) e diagnóstico pela tabela da RN03 com os limiares vigentes (RF08). Score e diagnóstico indisponíveis não são inventados (A1, E1). |
| UC05 | Consultar médias da fila | Implementado | `MovimentacaoDaFilaPage` com médias mensais de entradas (autorizadas) e saídas (marcadas) por item e período (RF10). Escopo Geres (A1), recálculo (A2), nova tentativa (E1) e resultado vazio sem média fictícia (E2). |
| UC06 | Configurar limiares | Implementado | Entidade `Limiar`, `LimiarService`/`LimiaresPage`, só para o Gestor GRAMB. Valida a faixa permitida (E1), permite cancelar (A1) e restaurar 70% e 1,30 (A2). Auditoria com valor anterior e novo (RNF11) e reclassificação imediata. |
| UC07 | Alertar especialidades críticas | Implementado | Entidade `Alerta`, `AlertaService`/`AlertasPage` e job do Temporizador após a carga (AD10). Crítica = vermelho ou Vazio Assistencial (RN04), um alerta por ciclo de carga (RF12), lido ao abrir (A1, P-C05). Sem alertas (A2), classificação indisponível (E1), nova tentativa (E2). Só dentro do sistema (AD12). |
| UC08 | Exportar painel | Implementado | `ExportacaoService` com `IExportador` e os adaptadores `ExportadorPdf` (QuestPDF) e `ExportadorPlanilha` (ClosedXML) (AD11). Saída com filtros, escopo e data da última carga, só com agregados (RF13, RNF04), em PDF (A1) ou planilha (A2). Sem dados, nenhum arquivo é gerado (E1); erro de geração permite nova tentativa (E2). |
| UC09 | Importar dados do CMCE | Implementado | Carga diária a partir da hora configurada (P-C02, RF14). Valida estrutura (versão do lote) e registros (passo 3). Erro de estrutura rejeita a carga inteira; registros inválidos são isolados em `Inconsistencia` e o restante é aceito (A2, E2, P-C09). Registra início, fim, resultado, volume e causa (RF23). Com o CMCE fora, registra a falha e mantém a última carga válida (E1); a nova tentativa respeita um intervalo configurável. Reprocessamento manual pelo Administrador (A1) e reprocesso do Outbox (R02) na `IntegracaoPage` [validar V08]. |
| UC10 | Gerenciar usuários e perfis | Implementado | `UsuarioService`/`UsuariosPage`: listar, cadastrar, editar, inativar com confirmação e reativar (A1). Vínculo validado pelo perfil; perfis estaduais sem vínculo (A2, P-C09) [validar V18]. Login duplicado ou dado inválido é recusado (E1). Senha inicial definida pelo Administrador (mínimo de 12 caracteres) [validar]. Auditoria com antes e depois (RNF11). Conta inativa ou alterada perde a sessão na próxima requisição [validar V15]. |
| UC11 | Consultar oferta por Geres e unidade | Implementado | `OfertaTerritorialPage`: lista total e oferta por Geres (RF03) e por unidade, com soma das unidades = Geres (RF04). Gestor Geres vê só a sua região (A1); sem unidades no recorte (E1). |
| UC12 | Consultar perdas primária e secundária | Implementado | `PerdasPage` com perdas por especialidade, Geres, unidade e período (RF18, RF19). Alterna a visão (A1) e avisa sobre unidades sem registro de atendimento (E2, RN11). |
| UC13 | Consultar prazo e vagas livres | Implementado | `ProjecaoDaFilaPage`: vagas livres, crescimento mensal, meses para zerar e prazo realista (RF09, RF20). Mostra "oferta insuficiente" (A1) e "N/A" com denominador zero (E1). |
| UC14 | Autenticar usuário | Implementado | Login, hash de senha, JWT em cookie HttpOnly e renovação por atividade. Conta inativa é negada com a mesma mensagem genérica (E2). |
| UC15 | Elaborar agenda | Implementado | `ElaboracaoDeAgendaPage`: o Operador da UE informa as vagas por item, mês, data e horário (RF25). Duplicidade e data fora da competência são recusadas indicando a linha (E1). Copiar o mês anterior (A1), rascunho invisível à Central (A2), envio como "enviada" com autor, data e hora e aviso à Central (RF26). Falha mantém o rascunho (E2). As vagas ficam "propostas" até o UC17. |
| UC16 | Atualizar agenda | Implementado | `AtualizacaoDeAgendaPage`: inclui, altera ou cancela vagas com motivo obrigatório (E1); registra motivo, autor, data e valores antes e depois em `AlteracaoAgenda` (RF27) [validar V05]. Lista os pacientes marcados afetados e pede confirmação; sem ela nada muda (A3). Em agenda aceita, a alteração fica pendente até o UC18 [validar V04]; em agenda só enviada, vale na hora. |
| UC17 | Registrar agenda na regulação | Implementado | `ConferenciaDeAgendasPage`: a Central confere e aceita; as vagas viram disponíveis e a agenda é registrada no CMCE pelo Outbox, com "pendente de sincronização" se o CMCE estiver fora (E1, P-C01). Devolução com motivo (A1, RF28). Tudo numa transação (E2). Versão da agenda conferida. As agendas da carga chegam aceitas. |
| UC18 | Registrar atualizações das agendas | Implementado | `AlteracoesDeAgendaPage`: alterações pendentes com motivo e pacientes afetados (acesso auditado). Aprovar atualiza as vagas (cancela, cria ou move) e sincroniza o CMCE (E1 pendente), marca os afetados para o UC34 e avisa a secretaria (RF29, RN12). Sem afetados, segue normal (A2). Se o cancelamento deixar as cotas das Geres acima da oferta, avisa o Gestor GRAMB (V27). Devolução com motivo sem alterar vagas (A1). Agenda alterada desde a abertura pede nova conferência (E2). |
| UC19 | Liberar cotas às Geres | Implementado | `LiberacaoDeCotasPage`: o Gestor GRAMB define a cota de cada Geres por item e competência, vendo oferta e saldo (RF30). A soma não pode exceder a oferta, e o excesso é mostrado (E1, RN07). A Geres não pode ficar abaixo do que já distribuiu. Período anterior como base (A1), rascunho sem alterar saldo oficial (A2), auditoria (RNF11). A carga ainda cria a cota inicial como dado do CMCE [validar V09]. |
| UC20 | Distribuir cotas aos municípios | Implementado | `DistribuicaoDeCotasPage`: o Gestor Geres reparte a cota da sua Geres entre os municípios, vendo a demanda de cada um (RF31). A soma não pode exceder a cota da Geres (E1, RN07); município de outra Geres é recusado (E2); a cota não fica abaixo do que já foi usado. A1, A2 e auditoria. Municípios vêm de um catálogo fictício textual [validar V01]. |
| UC21 | Consultar cotas | Implementado | Escopo por perfil na `EscopoPolicy` (AD06). Filtros de especialidade, competência e território (passo 4), DTO próprio, estado vazio (E1) e data da última sincronização com aviso (E2). |
| UC22 | Remanejar vagas disponíveis | Implementado | `RemanejamentoPage`: o Gestor GRAMB transfere saldo não usado entre Geres ou entre municípios (RF33). O total é preservado e a origem nunca fica negativa (RN07, E1); entre municípios de Geres diferentes, as cotas regionais acompanham. Justificativa obrigatória (E3), auditoria com antes e depois e aviso aos gestores das Geres envolvidas (passo 6). Concorrência por versão (E2). O Gestor Geres sugere por aviso ao Gestor GRAMB (A1, P-C12) [validar V19]; a sugestão passa pelas mesmas validações do remanejamento e exige origem na Geres do gestor (decidido em 06/12/2026). |
| UC23 | Realizar solicitação | Implementado | Busca do paciente por CNS ou CPF fictício no município, com acesso registrado (passos 1–2, RNF14). Cadastro com dados mínimos quando não encontrado (A1); o domínio só aceita documento que não pode ser real [validar V13]. Rascunho (A2), campo obrigatório (E1), duplicidade com confirmação (E2) e transação (E3). |
| UC24 | Ajustar solicitação | Implementado | Mostra o motivo do retorno; permite corrigir justificativa, dados clínicos e prioridade e incluir um complemento textual (passo 3) [validar V12]. Reenvio à avaliação (RN09); pendência não resolvida é recusada (E1); cancelamento com justificativa (A1). |
| UC25 | Avaliar solicitação | Implementado | Pendentes ordenadas por prioridade e tempo desde o envio (RF36), filtros por item e prioridade, complemento visível e histórico do paciente com acesso auditado (A1). Decisão já tomada por outro regulador informa e recarrega (E1). |
| UC26 | Autorizar solicitação | Implementado | O médico define a prioridade ao autorizar (passo 1) e pode deixar observação ao agendador (A1). Histórico, inclusão ordenada na fila (UC30) e aviso à secretaria (passo 4). Tudo numa transação (E1). |
| UC27 | Rejeitar solicitação | Implementado | Rejeição com justificativa obrigatória (E1), histórico e aviso à secretaria (passo 4). |
| UC28 | Retornar solicitação | Implementado | Retorno com motivo obrigatório (E1), histórico e aviso à secretaria para o UC24 (passo 4). |
| UC29 | Consultar fila de pacientes | Implementado | Fila ordenada pela RN08 no escopo do perfil (RF16), com posição na fila do item e município, prioridade, protocolo e tempo de espera (RF40). Filtros por item, prioridade e município; paginação de até 200 por página (RNF15). O gestor vê só totais e tempo médio, sem dados pessoais (A1, D10). Fila vazia mostra o estado vazio (E1). O `FilaController` devolve DTO. |
| UC30 | Atualizar fila de pacientes | Implementado | Atualização interna na autorização, marcação e desmarcação. |
| UC31 | Realizar marcação | Implementado | Agendamento transacional, concorrência, justificativa de exceção, comprovante e outbox. O estado de sincronização com o CMCE (pendente, sincronizado ou falhou) aparece na marcação e no comprovante (E3, RNF07). Cota esgotada sugere remanejamento (E1); vagas recarregadas após conflito (E2). |
| UC32 | Emitir comprovante | Implementado | Comprovante com paciente fictício, especialidade, unidade, endereço fictício, data, horário e orientações (RF44), com situação no CMCE. Reemissão com o mesmo código (A1) e impressão. Sem endereço, emite com aviso (E1). |
| UC33 | Desmarcar agendamento | Implementado | Desmarcação pelo município com motivo: libera a vaga, restitui a cota, devolve à fila com a autorização original (RN10) e grava no Outbox (E2). Registra origem e motivo; a desmarcação pode vir de alteração de agenda pela Central (A1). Marcação já atendida é impedida (E1). |
| UC34 | Realocar pacientes | Implementado | `RealocacaoPage`: a Central vê os afetados vindos do UC18 com até 5 vagas equivalentes (mesmo item; mesma unidade e horário mais próximo primeiro). Valida cota do município (RN07) e disponibilidade (E1, recarrega). Numa transação, encerra a marcação anterior, reabre a vaga antiga (RN10), cria a nova, ajusta as cotas e grava os dois eventos no Outbox (E2 pendente). Novo comprovante e aviso à secretaria. Sem vaga equivalente, devolve à fila (A1). Nunca há duas marcações ativas. |
| UC35 | Registrar atendimento | Implementado | Marcações do dia da unidade com filtro por data (passo 1), registro individual ou em lote (A1, tudo ou nada), duplicidade impedida (E1) e formulário mantido em falha (E2). |
| UC36 | Registrar não comparecimento | Implementado | Falta manual com motivo (A1). Falta automática após 48 h sem registro, feita pelo Temporizador com prazo do `ParametroService` (A2, RN11, P-C11). Correção pela unidade dentro do prazo configurável [validar RN06/V03]. Histórico e auditoria; realizada não aceita falta (E1). |

## Diferenças e itens de validação

- A arquitetura anuncia 36 diagramas de sequência. Nas páginas 43–47 do PDF, S21–S36 são placeholders. Eles foram desenhados em PlantUML a partir do código (`docs/diagramas/sequencia/`) e ainda precisam entrar no PDF da Arquitetura.
- A arquitetura descreve páginas por fronteira. Esta versão agrupa filtro e resumo no Painel (`FiltrosDoPainelPage` virou um componente de filtros comum às páginas do painel) e avaliação e decisão em Avaliações. UC09 e UC30 executam internamente. O UC32 possui tela para consulta e reemissão do comprovante.
- A persistência concentra o contrato de repositório em uma interface comum e mapeia os perfis em enum. A arquitetura prevê interfaces por entidade e entidades de referência para Geres, município, unidade e perfil. O protótipo usa referências territoriais textuais, agora com uma segunda Geres e unidade fictícias para o histórico do simulador [validar V01].
- **Indicadores (AD09).** São gravados por item, unidade, Geres e competência.
  - Os meses anteriores e a Geres II vêm do movimento agregado do CMCE simulado [validar V10/V11].
  - O mês atual da unidade de demonstração é calculado com os dados do GRAMB:
    - demanda = solicitações enviadas no mês;
    - entradas = autorizações do mês;
    - saídas = marcações do mês;
    - lista total = solicitações em aberto (aguardando avaliação, retornadas ou autorizadas) [validar].
- **Parâmetros (AD08).** Faixas da RN02, limiares padrão, faixa permitida dos limiares [validar V17], 48 h de desatualização e de falta, 7 dias para corrigir a falta [validar], tentativas do Outbox e fuso ficam na seção `Parametros` do `appsettings.json`. Os limiares em vigor ficam na tabela `limiares` (UC06).
- **Outbox (R02).** A outbox confirma o envio simulado. Depois das tentativas configuradas, o evento fica com situação "Falhou", visível na marcação e no comprovante. Faltam a operação de reprocessamento manual e a validação com o contrato externo.
- **Alerta lido (P-C05).** Vale para todos os gestores do escopo, com `LidoEm` e `LidoPor` [validar V16].
- **Migrações.** A migração `UC01PainelIndicadores` descarta os indicadores antigos, que a carga recalcula. Ela preserva os eventos de outbox já enviados.
- **Ordem da fila.** A fila compara a prioridade clínica numericamente em ordem decrescente, depois o instante de autorização e a ordem de entrada. A escala de demonstração é 1–3 e precisa ser alinhada com o contrato e a classificação da equipe.
- **Comprovante e exportação.** O comprovante usa a impressão do navegador. A exportação agregada do painel depende da instalação de QuestPDF e ClosedXML.
- **RNF ainda sem validação.** Metas de desempenho, disponibilidade, backup e recuperação, escala de fila, políticas de TLS da implantação e segurança para dados reais exigem validação adicional.

- **Simulação do CMCE.** O CMCE simulado aceita `Cmce:FalharCarga=true` para demonstrar o UC09 E1 e `Cmce:RegistrosInvalidos=true` para demonstrar o relatório de inconsistências (A2).

- **Agendas e realocação.**
  - Agendas novas nascem em rascunho e as vagas ficam "propostas" até o aceite da Central (UC17). Só vagas disponíveis de agendas aceitas contam como oferta (indicadores e RN07).
  - Uma vaga cancelada ou movida com paciente marca a marcação como "aguardando realocação" (UC34).
  - A realocação usa `IRepositorio.Transacao` para gravar em dois passos de forma atômica.
  - O Outbox passou a referenciar `AlvoId` (marcação ou agenda).
- **Oferta abaixo das cotas (V27) — resolvido em 06/12/2026.** Quando a Central aprova cancelamentos de vagas (UC18) e a soma das cotas das Geres passa da nova oferta do item, o `AgendaService` cria uma `Notificacao` para o Gestor GRAMB com item, oferta atual e excedente. A aprovação vale normalmente, nenhuma cota é alterada e a RN07 não muda: a correção continua sendo feita pelo Gestor Geres (UC20) e pelo Gestor GRAMB (UC19). Coberto por teste xUnit (com e sem excedente) e conferido no PostgreSQL (oferta 33 → 32 com cotas em 33 gera um aviso com excedente de 1).
- **Avisos.** Ficam só dentro do sistema, para o perfil e o território (`Notificacao`, página Avisos) [validar V07].
- **Documentos fictícios.** O CNS fictício começa com 000 e o CPF fictício tem dígito verificador inválido [validar V13].

## Continuidade

1. ~~Executar `node tests/fluxo.mjs` com a API rodando e banco descartável.~~ Feito em 06/12/2026. Falta repetir no Windows, conferir o UC08 abrindo os arquivos exportados e, se houver tempo, levar ao `fluxo.mjs` os cenários UC16/UC18/UC34/UC22.
2. Renderizar S21–S36 com PlantUML e reexportar a Arquitetura v1.1 com as figuras e a rastreabilidade de `docs/CONFORMIDADE.md` (V26).
3. Validar com o grupo as decisões marcadas com [validar].
