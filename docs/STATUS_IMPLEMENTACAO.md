# Status da implementação

A tabela cobre os 36 casos do Documento Mestre. As referências de arquitetura orientaram as dependências entre camadas. O fluxo abaixo usa dados fictícios e o adaptador simulado do CMCE.

Atualização de 05/12/2026 (meta da entrega final, ver `docs/PLANO_IMPLEMENTACAO.md`): 15 casos passaram a Implementado. O UC08 está pronto, mas falta instalar QuestPDF e ClosedXML. Build e 24 testes xUnit passam. O `tests/fluxo.mjs` foi ampliado para cobrir painel, escopo e limiares e precisa ser executado com a API rodando.

| Caso | Nome | Estado | Cobertura e lacunas |
| --- | --- | --- | --- |
| UC01 | Visualizar painel geral | Implementado | Lista total, oferta, ocupação, demanda e fila por especialidade com total do recorte (RF01). Cobertura e pressão (RF02), score e faixa (RN02), destaque de especialidade crítica, data da carga (RF15), aviso de desatualização (RN05) e estado sem carga. Inclui nova tentativa (E1) e atalhos para UC02/UC03/UC04/UC08 (A2). |
| UC02 | Filtrar painel | Implementado | Filtros de especialidade, Geres, unidade e competência combinados por interseção. Limpar filtros (A1). Filtro fora do escopo bloqueado com 403 e auditado (E2, RF16). Os filtros ficam na URL e valem para as visões estendidas. |
| UC03 | Detalhar especialidade | Implementado | `DetalhamentoPage` com histórico mensal de oferta, fila, ocupação e perdas em ordem cronológica (RF06). Troca de período (A1), sem histórico (E1) e retorno ao painel (E2). |
| UC04 | Consultar score e diagnóstico | Implementado | `DiagnosticoService`/`ScoreEDiagnosticoPage`. Score = fila ÷ demanda, faixas por parâmetro (RF07) e diagnóstico pela tabela da RN03 com os limiares vigentes (RF08). Score e diagnóstico indisponíveis não são inventados (A1, E1). |
| UC05 | Consultar médias da fila | Implementado | `MovimentacaoDaFilaPage` com médias mensais de entradas (autorizadas) e saídas (marcadas) por item e período (RF10). Escopo Geres (A1), recálculo (A2), nova tentativa (E1) e resultado vazio sem média fictícia (E2). |
| UC06 | Configurar limiares | Implementado | Entidade `Limiar`, `LimiarService`/`LimiaresPage`, só para o Gestor GRAMB. Valida a faixa permitida (E1), permite cancelar (A1) e restaurar 70% e 1,30 (A2). Auditoria com valor anterior e novo (RNF11) e reclassificação imediata. |
| UC07 | Alertar especialidades críticas | Implementado | Entidade `Alerta`, `AlertaService`/`AlertasPage` e job do Temporizador após a carga (AD10). Crítica = vermelho ou Vazio Assistencial (RN04), um alerta por ciclo de carga (RF12), lido ao abrir (A1, P-C05). Sem alertas (A2), classificação indisponível (E1), nova tentativa (E2). Só dentro do sistema (AD12). |
| UC08 | Exportar painel | Parcial | `ExportacaoService`, `IExportador`, `ExportacaoController`, `ExportacaoPage` e download prontos. Só agregados (RNF04); sem dados não gera arquivo (E1); erro de geração com nova tentativa (E2). **Falta instalar QuestPDF e ClosedXML e escrever os dois adaptadores** (a instalação de pacotes depende de autorização). |
| UC09 | Importar dados do CMCE | Parcial | Carga diária simulada que agora importa o movimento mensal agregado (6 meses, 2 Geres) e grava indicadores por competência com score e diagnóstico (AD09). Faltam rejeição parcial, relatório de inconsistências, reprocessamento manual e janela formal. |
| UC10 | Gerenciar usuários e perfis | Pendente | Fluxo previsto para uma próxima etapa. |
| UC11 | Consultar oferta por Geres e unidade | Implementado | `OfertaTerritorialPage`: lista total e oferta por Geres (RF03) e por unidade, com soma das unidades = Geres (RF04). Gestor Geres vê só a sua região (A1); sem unidades no recorte (E1). |
| UC12 | Consultar perdas primária e secundária | Implementado | `PerdasPage` com perdas por especialidade, Geres, unidade e período (RF18, RF19). Alterna a visão (A1) e avisa sobre unidades sem registro de atendimento (E2, RN11). |
| UC13 | Consultar prazo e vagas livres | Implementado | `ProjecaoDaFilaPage`: vagas livres, crescimento mensal, meses para zerar e prazo realista (RF09, RF20). Mostra "oferta insuficiente" (A1) e "N/A" com denominador zero (E1). |
| UC14 | Autenticar usuário | Implementado | Login, hash de senha, JWT em cookie HttpOnly e renovação por atividade. Conta inativa (E2) depende do UC10. |
| UC15 | Elaborar agenda | Parcial | Agenda mensal gerada na carga e consultável. Falta elaboração manual. |
| UC16 | Atualizar agenda | Pendente | Fluxo previsto para uma próxima etapa. |
| UC17 | Registrar agenda na regulação | Parcial | Agenda simulada persistida pela carga. Falta conferência pela Central. |
| UC18 | Registrar atualizações das agendas | Pendente | Fluxo previsto para uma próxima etapa. |
| UC19 | Liberar cotas às Geres | Parcial | Cota regional fictícia na carga. Falta liberação por gestor. |
| UC20 | Distribuir cotas aos municípios | Parcial | Cota municipal fictícia na carga. Falta distribuição por gestor da Geres. |
| UC21 | Consultar cotas | Implementado | Escopo por perfil na `EscopoPolicy` (AD06). Filtros de especialidade, competência e território (passo 4), DTO próprio, estado vazio (E1) e data da última sincronização com aviso (E2). |
| UC22 | Remanejar vagas disponíveis | Pendente | Fluxo previsto para uma próxima etapa. |
| UC23 | Realizar solicitação | Parcial | Criação, rascunho e confirmação de duplicidade com pacientes pré-cadastrados. Faltam busca por CNS/CPF e cadastro. |
| UC24 | Ajustar solicitação | Parcial | Ajuste textual, reenvio pela origem e cancelamento com motivo. Faltam anexos e revisão de outros campos. |
| UC25 | Avaliar solicitação | Implementado | Pendentes ordenadas por prioridade e tempo desde o envio (RF36), filtros por item e prioridade, histórico do paciente com acesso auditado (A1). Decisão já tomada por outro regulador informa e recarrega (E1). Anexos dependem do UC24 [validar V12]. |
| UC26 | Autorizar solicitação | Implementado | Autorização, histórico e inclusão ordenada na fila. Lacunas: médico definir prioridade, observação (A1) e aviso à secretaria [validar V14]. |
| UC27 | Rejeitar solicitação | Implementado | Rejeição com motivo e histórico. |
| UC28 | Retornar solicitação | Implementado | Retorno com motivo e histórico. |
| UC29 | Consultar fila de pacientes | Parcial | Fila por especialidade com ordem, prioridade, protocolo e autorização. Faltam filtros e paginação por volume. |
| UC30 | Atualizar fila de pacientes | Implementado | Atualização interna na autorização, marcação e desmarcação. |
| UC31 | Realizar marcação | Implementado | Agendamento transacional, concorrência, justificativa de exceção, comprovante e outbox. O estado de sincronização com o CMCE (pendente, sincronizado ou falhou) aparece na marcação e no comprovante (E3, RNF07). Cota esgotada sugere remanejamento (E1); vagas recarregadas após conflito (E2). |
| UC32 | Emitir comprovante | Implementado | Comprovante com paciente fictício, especialidade, unidade, data e horário, com reemissão, impressão e situação no CMCE. |
| UC33 | Desmarcar agendamento | Parcial | Desmarcação pelo município, restauração transacional e outbox. Falta origem de alteração de agenda. |
| UC34 | Realocar pacientes | Pendente | Fluxo previsto para uma próxima etapa. |
| UC35 | Registrar atendimento | Implementado | Marcações do dia da unidade com filtro por data (passo 1), registro individual ou em lote (A1, tudo ou nada), duplicidade impedida (E1) e formulário mantido em falha (E2). |
| UC36 | Registrar não comparecimento | Implementado | Falta manual com motivo (A1). Falta automática após 48 h sem registro, feita pelo Temporizador com prazo do `ParametroService` (A2, RN11, P-C11). Correção pela unidade dentro do prazo configurável [validar RN06/V03]. Histórico e auditoria; realizada não aceita falta (E1). |

## Diferenças e itens de validação

- A arquitetura anuncia 36 diagramas de sequência. Nas páginas 43–47 do PDF, S21–S36 aparecem como marcadores textuais de imagem acompanhados de legenda. Os objetos gráficos associados são placeholders. Os fluxos dessa faixa foram consultados no Documento Mestre.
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

## Continuidade

1. Instalar QuestPDF e ClosedXML e concluir os adaptadores do UC08.
2. Executar `node tests/fluxo.mjs` com a API rodando e banco descartável.
3. Meta estendida: UC29, UC10, UC09 (inconsistências e reprocesso manual), UC19 e UC20.
4. Entregar gestão de agendas e cotas com testes de transferência regional, limites hierárquicos e realocação.
5. Desenhar S21–S36 em PlantUML e atualizar a rastreabilidade conforme os fluxos evoluírem.
