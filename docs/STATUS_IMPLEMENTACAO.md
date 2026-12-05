# Status da implementação

A tabela cobre os 36 casos do Documento Mestre. As referências de arquitetura orientaram as dependências entre camadas. O fluxo abaixo usa dados fictícios e o adaptador simulado do CMCE.

| Caso | Nome | Estado | Cobertura e lacunas |
| --- | --- | --- | --- |
| UC01 | Visualizar painel geral | Parcial | Indicadores agregados, data da carga e aviso. Faltam séries, score e detalhamento. |
| UC02 | Filtrar painel | Parcial | Filtro por especialidade na interface e por unidade na API. Faltam demais dimensões. |
| UC03 | Detalhar especialidade | Pendente | Fluxo previsto para uma próxima etapa. |
| UC04 | Consultar score e diagnóstico | Pendente | Fluxo previsto para uma próxima etapa. |
| UC05 | Consultar médias da fila | Pendente | Fluxo previsto para uma próxima etapa. |
| UC06 | Configurar limiares | Pendente | Fluxo previsto para uma próxima etapa. |
| UC07 | Alertar especialidades críticas | Pendente | Fluxo previsto para uma próxima etapa. |
| UC08 | Exportar painel | Pendente | Fluxo previsto para uma próxima etapa. |
| UC09 | Importar dados do CMCE | Parcial | Carga inicial e diária simulada em segundo plano. Faltam rejeição parcial, relatório de inconsistências e janela formal. |
| UC10 | Gerenciar usuários e perfis | Pendente | Fluxo previsto para uma próxima etapa. |
| UC11 | Consultar oferta por Geres e unidade | Parcial | Oferta agregada por unidade e Geres na API, com uma unidade fictícia. Falta navegação territorial. |
| UC12 | Consultar perdas primária e secundária | Parcial | Fórmulas agregadas na API. Falta tela de análise por período. |
| UC13 | Consultar prazo e vagas livres | Parcial | Vagas livres no painel. Falta projeção de prazo e recorte temporal. |
| UC14 | Autenticar usuário | Implementado | Login, hash de senha, JWT em cookie HttpOnly e renovação por atividade. |
| UC15 | Elaborar agenda | Parcial | Agenda mensal gerada na carga e consultável. Falta elaboração manual. |
| UC16 | Atualizar agenda | Pendente | Fluxo previsto para uma próxima etapa. |
| UC17 | Registrar agenda na regulação | Parcial | Agenda simulada persistida pela carga. Falta conferência pela Central. |
| UC18 | Registrar atualizações das agendas | Pendente | Fluxo previsto para uma próxima etapa. |
| UC19 | Liberar cotas às Geres | Parcial | Cota regional fictícia na carga. Falta liberação por gestor. |
| UC20 | Distribuir cotas aos municípios | Parcial | Cota municipal fictícia na carga. Falta distribuição por gestor da Geres. |
| UC21 | Consultar cotas | Parcial | Consulta por perfil/território, cota, uso, saldo e filtro por especialidade. Faltam filtros de competência e território na tela. |
| UC22 | Remanejar vagas disponíveis | Pendente | Fluxo previsto para uma próxima etapa. |
| UC23 | Realizar solicitação | Parcial | Criação, rascunho e confirmação de duplicidade com pacientes pré-cadastrados. Faltam busca por CNS/CPF e cadastro. |
| UC24 | Ajustar solicitação | Parcial | Ajuste textual, reenvio pela origem e cancelamento com motivo. Faltam anexos e revisão de outros campos. |
| UC25 | Avaliar solicitação | Parcial | Listagem e leitura de dados clínicos fictícios, com decisão. Faltam anexos e filtros adicionais. |
| UC26 | Autorizar solicitação | Implementado | Autorização, histórico e inclusão ordenada na fila. |
| UC27 | Rejeitar solicitação | Implementado | Rejeição com motivo e histórico. |
| UC28 | Retornar solicitação | Implementado | Retorno com motivo e histórico. |
| UC29 | Consultar fila de pacientes | Parcial | Fila por especialidade com ordem, prioridade, protocolo e autorização. Faltam filtros e paginação por volume. |
| UC30 | Atualizar fila de pacientes | Implementado | Atualização interna na autorização, marcação e desmarcação. |
| UC31 | Realizar marcação | Parcial | Agendamento transacional, concorrência, justificativa de exceção, comprovante e outbox. Falta exibir estado de sincronização. |
| UC32 | Emitir comprovante | Implementado | Comprovante com paciente fictício, especialidade, unidade, data e horário, com reemissão e impressão. |
| UC33 | Desmarcar agendamento | Parcial | Desmarcação pelo município, restauração transacional e outbox. Falta origem de alteração de agenda. |
| UC34 | Realocar pacientes | Pendente | Fluxo previsto para uma próxima etapa. |
| UC35 | Registrar atendimento | Parcial | Registro manual após o horário, com escopo de unidade. Falta filtro por dia e continuação do teste E2E. |
| UC36 | Registrar não comparecimento | Parcial | Falta manual e registro no histórico. Faltam ausência automática em 48 h e correção pela unidade. |

## Diferenças e itens de validação

- A arquitetura anuncia 36 diagramas de sequência. Nas páginas 43–47 do PDF, S21–S36 aparecem como marcadores textuais de imagem acompanhados de legenda. Os objetos gráficos associados são placeholders. Os fluxos dessa faixa foram consultados no Documento Mestre.
- A arquitetura descreve páginas por fronteira. Esta versão agrupa filtro e resumo no Painel, e avaliação e decisão em Avaliações. UC09 e UC30 executam internamente. O UC32 possui tela para consulta e reemissão do comprovante.
- A persistência concentra o contrato de repositório em uma interface comum e mapeia os perfis em enum. A arquitetura prevê interfaces por entidade e entidades de referência para Geres, município, unidade e perfil. O protótipo usa referências territoriais textuais.
- O simulador fornece o catálogo. As agendas e cotas fictícias são montadas pela carga local. A validação de lote, histórico de cargas com falhas e conferência pela Central ainda precisam ser implementados.
- A outbox confirma o envio simulado, com novas tentativas configuráveis. Faltam operação de reprocessamento manual, estado de sincronização na interface e validação com o contrato externo.
- A fila compara prioridade clínica numericamente em ordem decrescente, depois usa instante de autorização e ordem de entrada. A escala de demonstração é 1–3 e precisa ser alinhada com o contrato e a classificação da equipe.
- O comprovante usa impressão do navegador. A exportação agregada do painel com QuestPDF e ClosedXML continua pendente.
- Metas de desempenho, disponibilidade, backup e recuperação, escala de fila, políticas de TLS da implantação e segurança para dados reais exigem validação adicional.

## Continuidade

1. Validar o contrato CMCE e as referências territoriais com a equipe. Completar carga incremental e tratamento de linhas inválidas.
2. Entregar gestão de agendas e cotas com testes de transferência regional, limites hierárquicos e realocação.
3. Completar correção de ausência automática, indicadores históricos, alertas e exportação agregada.
4. Revisar visualmente os diagramas com os arquivos originais e atualizar a rastreabilidade conforme os fluxos evoluírem.

