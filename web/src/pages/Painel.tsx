import { useState, type FormEvent, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api, baixar, consulta } from '../api/http'
import { Aviso, Tabela, decimal, formatarCompetencia, formatarData, percentual, useDados, type Item } from '../components/dados'

// ---------- Tipos (espelham os DTOs agregados da API: nenhum dado de paciente, RNF04) ----------

export type Indicador = { itemId: string; item: string; unidade: string; geres: string; competencia: string;
  listaTotal: number; oferta: number; ocupacao: number; demanda: number; fila: number; faltas: number; realizados: number;
  entradas: number; saidas: number; vagasLivres: number; taxaOcupacao: number | null; cobertura: number | null;
  pressaoFila: number | null; perdaPrimaria: number | null; perdaSecundaria: number | null; mesesParaZerar: number | null;
  crescimentoMensal: number; ofertaInsuficiente: boolean; prazoRealista: number | null; score: number | null;
  faixa: string | null; diagnostico: string | null; critico: boolean }
type Painel = { ultimaCarga: string | null; desatualizado: boolean; competencia: string | null; indicadores: Indicador[]; total: Indicador | null }
type Opcoes = { itens: Item[]; geres: string[]; unidades: string[]; competencias: string[] }
type Campo = 'item' | 'geres' | 'unidade' | 'competencia' | 'periodo'

const nomesFaixa: Record<string, string> = { Verde: 'Verde', Amarelo: 'Amarelo', Laranja: 'Laranja', Vermelho: 'Vermelho' }
const nomesDiagnostico: Record<string, string> = {
  Equilibrio: 'Equilíbrio', SobreofertaGerenciada: 'Sobreoferta Gerenciada',
  ParadoxoOperacional: 'Paradoxo Operacional', VazioAssistencial: 'Vazio Assistencial',
}

function Faixa({ faixa }: { faixa: string | null }) {
  return faixa ? <span className={'faixa faixa-' + faixa.toLowerCase()}>{nomesFaixa[faixa]}</span> : <span className="vazio">Indisponível</span>
}

function Barra({ valor, maximo, serie = 'oferta' }: { valor: number; maximo: number; serie?: 'oferta' | 'demanda' | 'fila' }) {
  const largura = maximo > 0 ? Math.round(valor / maximo * 100) : 0
  return <span className={'barra-valor serie-' + serie} aria-hidden="true"><span style={{ width: largura + '%' }} /></span>
}

const series = [{ chave: 'oferta', nome: 'Oferta' }, { chave: 'demanda', nome: 'Demanda' }, { chave: 'fila', nome: 'Fila' }] as const

function Comparativo({ indicadores }: { indicadores: Indicador[] }) {
  const totais = new Map<string, Pick<Indicador, 'item' | 'oferta' | 'demanda' | 'fila'>>()
  for (const indicador of indicadores) {
    const linha = totais.get(indicador.itemId) ?? { item: indicador.item, oferta: 0, demanda: 0, fila: 0 }
    for (const serie of series) linha[serie.chave] += indicador[serie.chave]
    totais.set(indicador.itemId, linha)
  }
  const linhas = [...totais.values()]
  const maximo = Math.max(1, ...linhas.flatMap(linha => series.map(serie => linha[serie.chave])))
  return <section className="comparativo" aria-labelledby="titulo-comparativo">
    <div className="barra"><h2 id="titulo-comparativo">Oferta, demanda e fila por especialidade</h2>
      <ul className="legenda">{series.map(serie => <li key={serie.chave} className={'serie-' + serie.chave}>{serie.nome}</li>)}</ul></div>
    <ul className="comparativo-linhas">{linhas.map(linha => <li key={linha.item}>
      <strong>{linha.item}</strong>
      <div className="comparativo-barras">{series.map(serie => <div key={serie.chave}>
        <Barra valor={linha[serie.chave]} maximo={maximo} serie={serie.chave} />
        <span><span className="so-leitor">{serie.nome}: </span>{decimal(linha[serie.chave], 0)}</span>
      </div>)}</div>
    </li>)}</ul>
  </section>
}

/** RF15 e RN05: data da última carga em toda tela de indicador, com aviso de desatualização. */
function Carga({ ultima, desatualizado }: { ultima?: string | null; desatualizado?: boolean }) {
  if (ultima === undefined) return null
  if (!ultima) return <p className="aviso erro">Nenhuma carga do CMCE disponível: não há dados para exibir.</p>
  return <>
    <p className="subtitulo">Última carga do CMCE: {formatarData(ultima)}</p>
    {desatualizado && <p className="aviso erro">Dados desatualizados: a última carga passou do limite configurado (RN05).</p>}
  </>
}

/** Filtros do painel (UC02) guardados na URL: valem para todas as visões estendidas (UC01 A2). */
function useFiltro() {
  const [params, setParams] = useSearchParams()
  const filtro = Object.fromEntries(['item', 'geres', 'unidade', 'competencia', 'de', 'ate']
    .map(k => [k, params.get(k) ?? undefined])) as Record<string, string | undefined>
  const alterar = (campo: string, valor: string) => {
    const novos = new URLSearchParams(params)
    if (valor) novos.set(campo, valor); else novos.delete(campo)
    setParams(novos, { replace: true })
  }
  return { filtro, alterar, limpar: () => setParams({}, { replace: true }), texto: consulta(filtro) }
}

function Filtros({ campos, acoes }: { campos: Campo[]; acoes?: ReactNode }) {
  const { filtro, alterar, limpar } = useFiltro()
  const { dados: opcoes, erro } = useDados<Opcoes>('/painel/opcoes')
  const select = (campo: string, rotulo: string, valores: [string, string][], todos = 'Todos') =>
    <label key={campo}>{rotulo}<select value={filtro[campo] ?? ''} onChange={e => alterar(campo, e.target.value)}>
      <option value="">{todos}</option>{valores.map(([v, n]) => <option key={v} value={v}>{n}</option>)}</select></label>
  const meses = (opcoes?.competencias ?? []).map(c => [c, formatarCompetencia(c)] as [string, string])
  return <div className="filtros" role="search">
    <Aviso erro={erro} />
    {campos.includes('competencia') && select('competencia', 'Competência', meses, 'Mais recente')}
    {campos.includes('geres') && select('geres', 'Geres', (opcoes?.geres ?? []).map(g => [g, g]), 'Todas')}
    {campos.includes('unidade') && select('unidade', 'Unidade', (opcoes?.unidades ?? []).map(u => [u, u]), 'Todas')}
    {campos.includes('item') && select('item', 'Especialidade', (opcoes?.itens ?? []).map(i => [i.id, i.nome]), 'Todas')}
    {campos.includes('periodo') && <>{select('de', 'De', meses, 'Início padrão')}{select('ate', 'Até', meses, 'Mês atual')}</>}
    <button type="button" className="secundario" onClick={limpar}>Limpar filtros</button>
    {acoes}
  </div>
}

function Falha({ erro, tentar }: { erro: string; tentar: () => void }) {
  if (!erro) return null
  return <div className="aviso erro" role="alert">{erro} <button className="secundario" onClick={tentar}>Tentar novamente</button></div>
}

// ---------- UC01 Visualizar painel geral + UC02 Filtrar painel ----------

export function PainelPage({ detalhes = false, alertas = false }: { detalhes?: boolean; alertas?: boolean }) {
  const { texto } = useFiltro()
  const { dados, erro, recarregar } = useDados<Painel>('/painel' + texto)
  const total = dados?.total
  const cards = total && [
    ['Oferta', decimal(total.oferta, 0)], ['Demanda mensal', decimal(total.demanda, 0)], ['Fila agregada', decimal(total.fila, 0)],
    ['Ocupação', percentual(total.taxaOcupacao)], ['Vagas livres', decimal(total.vagasLivres, 0)], ['Lista total', decimal(total.listaTotal, 0)],
  ]
  const criticos = dados?.indicadores.filter(x => x.critico).length ?? 0
  return <>
    <div className="cabecalho-painel"><div><h1>Painel de gestão da oferta</h1>
      <p className="subtitulo">Indicadores assistenciais{dados?.competencia ? ' · ' + formatarCompetencia(dados.competencia) : ''}</p></div>
      {detalhes && <Link className="link-botao" to={'/painel/exportacao' + texto}>Exportar painel</Link>}
    </div>
    <Falha erro={erro} tentar={recarregar} />
    <Carga ultima={dados?.ultimaCarga} desatualizado={dados?.desatualizado} />
    <Filtros campos={['competencia', 'geres', 'unidade', 'item']} />
    {cards && <div className="cards indicadores">{cards.map(([nome, valor]) => <article key={nome}><span>{nome}</span><strong>{valor}</strong></article>)}</div>}
    {total && <p className="subtitulo">A fila agregada reúne, conforme o recorte, dados do CMCE simulado e da operação local.
      A tela Fila de pacientes consulta as solicitações locais que aguardam marcação.</p>}
    {criticos > 0 && <div className="aviso atencao"><strong>{criticos} {criticos === 1 ? 'indicador crítico' : 'indicadores críticos'} no recorte</strong>
      {alertas && <Link to="/alertas">Consultar alertas</Link>}</div>}
    {!!dados?.indicadores.length && <Comparativo indicadores={dados.indicadores} />}
    <section>
      <div className="barra"><div><h2>Indicadores por especialidade</h2>
        <p className="subtitulo">Cobertura = oferta ÷ demanda. Score = fila ÷ demanda.</p></div>
        {detalhes && <Link className="link-botao" to={'/painel/risco' + texto}>Score e diagnóstico</Link>}
      </div>
      {!erro && <Tabela colunas={['Especialidade e unidade', 'Oferta e ocupação', 'Demanda e fila', 'Cobertura e score', 'Classificação']}
        linhas={dados?.indicadores.map(x => [
          <div className="celula-detalhe"><strong>{x.item}</strong><small>{x.unidade} · {x.geres}</small>
            {detalhes && <Link to={'/painel/detalhe' + consulta({ item: x.itemId, geres: x.geres, unidade: x.unidade })}>Ver histórico</Link>}</div>,
          <div className="celula-detalhe">{decimal(x.oferta, 0)}<small>Ocupação {percentual(x.taxaOcupacao)}</small></div>,
          <div className="celula-detalhe">{decimal(x.demanda, 0)}<small>Fila {decimal(x.fila, 0)} · Lista total {decimal(x.listaTotal, 0)}</small></div>,
          <div className="celula-detalhe">{decimal(x.cobertura)}<small>Score {decimal(x.score)}</small></div>,
          <div className="celula-detalhe"><span><Faixa faixa={x.faixa} />{x.critico && <> <span className="faixa faixa-vermelho">Crítico</span></>}</span>
            <small>{x.diagnostico ? nomesDiagnostico[x.diagnostico] : 'Diagnóstico indisponível'}</small></div>,
        ])} />}
    </section>
  </>
}

// ---------- UC03 Detalhar especialidade ----------

export function DetalhamentoPage() {
  const { filtro, texto } = useFiltro()
  const { dados, erro } = useDados<{ ultimaCarga: string | null; meses: Indicador[] }>(
    filtro.item ? '/painel/historico' + texto : '/painel/opcoes')
  const meses = filtro.item ? dados?.meses : undefined
  const maior = Math.max(1, ...(meses ?? []).flatMap(x => [x.oferta, x.fila]))
  return <>
    <h1>Detalhar especialidade</h1>
    <p className="subtitulo">Histórico mensal de oferta, fila e perdas (RF06).</p>
    {erro && <p className="aviso erro" role="alert">{erro} <Link to="/painel">Voltar ao painel</Link></p>}
    <Filtros campos={['item', 'geres', 'unidade', 'periodo']} />
    {!filtro.item && <p className="vazio">Escolha uma especialidade para ver o histórico.</p>}
    {meses && meses.length === 0 && <p className="vazio">Sem histórico para o período escolhido.</p>}
    {meses && meses.length > 0 && <section><h2>{meses[0].item}</h2>
      <Tabela colunas={['Competência', 'Oferta', 'Fila', 'Ocupação', 'Perda primária', 'Perda secundária', 'Demanda']}
        linhas={meses.map(x => [formatarCompetencia(x.competencia),
          <>{decimal(x.oferta, 0)} <Barra valor={x.oferta} maximo={maior} /></>, <>{decimal(x.fila, 0)} <Barra valor={x.fila} maximo={maior} serie="fila" /></>,
          percentual(x.taxaOcupacao), percentual(x.perdaPrimaria), percentual(x.perdaSecundaria), x.demanda])} />
      <p><Link to="/painel">Voltar ao painel</Link></p></section>}
  </>
}

// ---------- UC04 Consultar score e diagnóstico ----------

type Diagnostico = { ultimaCarga: string | null; desatualizado: boolean; limiares: { ocupacaoMinima: number; coberturaMaxima: number };
  faixas: { verdeAte: number; amareloAte: number; laranjaAte: number }; indicadores: Indicador[] }

export function ScoreEDiagnosticoPage() {
  const { texto } = useFiltro()
  const { dados, erro, recarregar } = useDados<Diagnostico>('/diagnostico' + texto)
  return <>
    <h1>Score e diagnóstico</h1>
    <Falha erro={erro} tentar={recarregar} />
    <Carga ultima={dados?.ultimaCarga} desatualizado={dados?.desatualizado} />
    {dados && <p className="subtitulo">Score = pressão da fila. Faixas: verde até {decimal(dados.faixas.verdeAte)}, amarelo até{' '}
      {decimal(dados.faixas.amareloAte)}, laranja até {decimal(dados.faixas.laranjaAte)}, vermelho acima. Limiares vigentes:
      ocupação mínima {percentual(dados.limiares.ocupacaoMinima)} e cobertura máxima {decimal(dados.limiares.coberturaMaxima)}.</p>}
    <Filtros campos={['item', 'geres', 'unidade', 'competencia']} />
    <section>{!erro && <Tabela colunas={['Especialidade', 'Unidade', 'Score', 'Faixa', 'Ocupação', 'Cobertura', 'Diagnóstico']}
      linhas={dados?.indicadores.map(x => [x.item, x.unidade,
        x.score === null ? <span className="vazio">Score indisponível (sem demanda)</span> : decimal(x.score),
        <Faixa faixa={x.faixa} />, percentual(x.taxaOcupacao), decimal(x.cobertura),
        x.diagnostico ? nomesDiagnostico[x.diagnostico] : <span className="vazio">Diagnóstico indisponível</span>])} />}</section>
  </>
}

// ---------- UC05 Consultar médias da fila ----------

export function MovimentacaoDaFilaPage() {
  const { texto } = useFiltro()
  const { dados, erro, recarregar } = useDados<{ ultimaCarga: string | null; meses: number; mediaEntradas: number | null;
    mediaSaidas: number | null; linhas: Indicador[] }>('/painel/medias-fila' + texto)
  return <>
    <h1>Movimentação da fila</h1>
    <p className="subtitulo">Médias mensais de entradas (autorizadas) e saídas (marcadas) da fila (RF10).</p>
    <Falha erro={erro} tentar={recarregar} />
    <Carga ultima={dados?.ultimaCarga} />
    <Filtros campos={['item', 'geres', 'unidade', 'periodo']} />
    {dados && dados.meses === 0 && <p className="vazio">Sem registros no período: nenhuma média é calculada.</p>}
    {dados && dados.meses > 0 && <>
      <div className="cards">
        <article><span>Média mensal de entradas</span><strong>{decimal(dados.mediaEntradas, 1)}</strong></article>
        <article><span>Média mensal de saídas</span><strong>{decimal(dados.mediaSaidas, 1)}</strong></article>
        <article><span>Meses no período</span><strong>{dados.meses}</strong></article>
      </div>
      <section><Tabela colunas={['Competência', 'Entradas', 'Saídas', 'Fila no mês']}
        linhas={dados.linhas.map(x => [formatarCompetencia(x.competencia), x.entradas, x.saidas, x.fila])} /></section>
    </>}
  </>
}

// ---------- UC06 Configurar limiares ----------

type Limiares = { ocupacaoMinima: number; coberturaMaxima: number; ocupacaoMinimaPadrao: number; coberturaMaximaPadrao: number;
  ocupacaoMinimaDe: number; ocupacaoMinimaAte: number; coberturaMaximaDe: number; coberturaMaximaAte: number;
  atualizadoPor: string | null; atualizadoEm: string | null }

export function LimiaresPage() {
  const { dados, erro: falha, recarregar } = useDados<Limiares>('/limiares')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [chave, setChave] = useState(0)
  const [enviando, setEnviando] = useState(false)
  async function gravar(corpo: object) {
    setErro(''); setSucesso(''); setEnviando(true)
    try { await api('/limiares', corpo); setSucesso('Limiares gravados e aplicados ao diagnóstico.'); recarregar() }
    catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }
  function salvar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const campos = new FormData(e.currentTarget)
    void gravar({ ocupacaoMinima: Number(campos.get('ocupacao')) / 100, coberturaMaxima: Number(campos.get('cobertura')) })
  }
  return <>
    <h1>Configurar limiares</h1>
    <p className="subtitulo">Limiares usados no diagnóstico assistencial (RN03). Alterações são auditadas.</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    {dados && <section><form key={chave + (dados.atualizadoEm ?? '')} onSubmit={salvar}>
      <div className="campos">
        <label>Ocupação mínima (%)<input name="ocupacao" type="number" step="0.1" required
          min={dados.ocupacaoMinimaDe * 100} max={dados.ocupacaoMinimaAte * 100} defaultValue={+(dados.ocupacaoMinima * 100).toFixed(2)} />
          <small>Permitido de {percentual(dados.ocupacaoMinimaDe)} a {percentual(dados.ocupacaoMinimaAte)}</small></label>
        <label>Cobertura máxima<input name="cobertura" type="number" step="0.01" required
          min={dados.coberturaMaximaDe} max={dados.coberturaMaximaAte} defaultValue={dados.coberturaMaxima} />
          <small>Permitido de {decimal(dados.coberturaMaximaDe)} a {decimal(dados.coberturaMaximaAte)}</small></label>
      </div>
      <div className="acoes"><button disabled={enviando}>Confirmar</button>
        <button type="button" className="secundario" onClick={() => { setChave(n => n + 1); setErro(''); setSucesso('') }}>Cancelar</button>
        <button type="button" className="secundario" disabled={enviando} onClick={() => void gravar({ restaurarPadroes: true })}>
          Restaurar padrões ({percentual(dados.ocupacaoMinimaPadrao)} e {decimal(dados.coberturaMaximaPadrao)})</button></div>
      {dados.atualizadoEm && <p className="subtitulo">Última alteração por {dados.atualizadoPor} em {formatarData(dados.atualizadoEm)}.</p>}
    </form></section>}
  </>
}

// ---------- UC07 Alertar especialidades críticas ----------

type Alerta = { id: string; item: string; unidade: string; geres: string; competencia: string; score: number | null;
  faixa: string | null; diagnostico: string | null; criadoEm: string; lidoEm: string | null }

export function AlertasPage() {
  const { dados, erro, recarregar } = useDados<{ ultimaCarga: string | null; naoAvaliados: number; alertas: Alerta[] }>('/alertas')
  const [aberto, setAberto] = useState<Alerta>()
  const [falha, setFalha] = useState('')
  async function abrir(id: string) {
    setFalha('')
    try { setAberto(await api<Alerta>('/alertas/' + id + '/abrir', {})); recarregar() }
    catch (e) { setFalha((e as Error).message) }
  }
  return <>
    <h1>Alertas</h1>
    <p className="subtitulo">Especialidades críticas: faixa vermelha ou Vazio Assistencial (RN04). Um alerta por carga.</p>
    <Falha erro={erro} tentar={recarregar} /><Aviso erro={falha} />
    <Carga ultima={dados?.ultimaCarga} />
    {dados && dados.naoAvaliados > 0 && <p className="aviso erro">Não foi possível avaliar a criticidade de {dados.naoAvaliados}{' '}
      indicador(es) por falta de classificação.</p>}
    {aberto && <section><h2>{aberto.item} · {aberto.unidade}</h2>
      <p>Faixa <Faixa faixa={aberto.faixa} /> · score {decimal(aberto.score)} · diagnóstico{' '}
        {aberto.diagnostico ? nomesDiagnostico[aberto.diagnostico] : 'indisponível'} · {formatarCompetencia(aberto.competencia)}</p>
      <Link to={'/painel/risco' + consulta({ geres: aberto.geres, unidade: aberto.unidade })}>Ver score e diagnóstico</Link></section>}
    <section>{dados && dados.alertas.length === 0 ? <p className="vazio">Nenhuma especialidade crítica no seu escopo.</p> :
      <Tabela colunas={['Especialidade', 'Unidade', 'Faixa', 'Score', 'Diagnóstico', 'Gerado em', 'Situação']}
        linhas={dados?.alertas.map(x => [x.item, x.unidade, <Faixa faixa={x.faixa} />, decimal(x.score),
          x.diagnostico ? nomesDiagnostico[x.diagnostico] : '—', formatarData(x.criadoEm),
          <button className="secundario" onClick={() => void abrir(x.id)}>{x.lidoEm ? 'Lido · abrir' : 'Abrir'}</button>])} />}
    </section>
  </>
}

// ---------- UC08 Exportar painel ----------

export function ExportacaoPage() {
  const { texto } = useFiltro()
  const { dados: formatos, erro: falha } = useDados<string[]>('/exportacao/formatos')
  const [formato, setFormato] = useState('')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [gerando, setGerando] = useState(false)
  async function exportar() {
    setErro(''); setSucesso(''); setGerando(true)
    try {
      await baixar('/exportacao' + (texto ? texto + '&' : '?') + 'formato=' + encodeURIComponent(formato || formatos![0]))
      setSucesso('Arquivo gerado com dados agregados, filtros e data da última carga.')
    } catch (e) { setErro((e as Error).message) }
    finally { setGerando(false) }
  }
  return <>
    <h1>Exportar painel</h1>
    <p className="subtitulo">PDF ou planilha só com dados agregados: nenhum dado de paciente (RNF04).</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    <Filtros campos={['item', 'geres', 'unidade', 'competencia']} />
    <section>{formatos && formatos.length === 0 ? <p className="aviso erro">Exportação indisponível neste ambiente.</p> :
      <div className="acoes"><label>Formato<select value={formato} onChange={e => setFormato(e.target.value)}>
        {formatos?.map(f => <option key={f} value={f}>{f === 'pdf' ? 'PDF' : 'Planilha (.xlsx)'}</option>)}</select></label>
        <button disabled={gerando || !formatos?.length} onClick={() => void exportar()}>Gerar arquivo</button></div>}
    </section>
  </>
}

// ---------- UC11 Consultar oferta por Geres e unidade ----------

type Territorial = { ultimaCarga: string | null; competencia: string | null; listaTotal: number; oferta: number;
  regioes: { geres: string; listaTotal: number; oferta: number; ocupacao: number;
    unidades: { unidade: string; listaTotal: number; oferta: number; ocupacao: number }[] }[] }

export function OfertaTerritorialPage() {
  const { texto } = useFiltro()
  const { dados, erro, recarregar } = useDados<Territorial>('/painel/oferta-territorial' + texto)
  return <>
    <h1>Oferta por Geres e unidade</h1>
    <Falha erro={erro} tentar={recarregar} />
    <Carga ultima={dados?.ultimaCarga} />
    <Filtros campos={['item', 'competencia']} />
    {dados && <div className="cards"><article><span>Lista total</span><strong>{decimal(dados.listaTotal, 0)}</strong></article>
      <article><span>Oferta</span><strong>{decimal(dados.oferta, 0)}</strong></article></div>}
    {dados && dados.regioes.length === 0 && <p className="vazio">Sem unidades no recorte.</p>}
    {dados?.regioes.map(r => <section key={r.geres}><h2>{r.geres}</h2>
      <p className="subtitulo">Lista total {decimal(r.listaTotal, 0)} · oferta {decimal(r.oferta, 0)} · ocupação {decimal(r.ocupacao, 0)}</p>
      <Tabela colunas={['Unidade executante', 'Lista total', 'Oferta', 'Ocupação', 'Detalhe']}
        linhas={r.unidades.map(u => [u.unidade, u.listaTotal, u.oferta, u.ocupacao,
          <Link to={'/painel' + consulta({ geres: r.geres, unidade: u.unidade })}>Ver no painel</Link>])} /></section>)}
  </>
}

// ---------- UC12 Consultar perdas primária e secundária ----------

type Perda = { item: string; geres: string; unidade: string; oferta: number; ocupacao: number; faltas: number; realizados: number;
  perdaPrimaria: number | null; perdaSecundaria: number | null; semRegistroAtendimento: boolean }

export function PerdasPage() {
  const { texto } = useFiltro()
  const [visao, setVisao] = useState<'ambas' | 'primaria' | 'secundaria'>('ambas')
  const { dados, erro, recarregar } = useDados<{ ultimaCarga: string | null; de: string; ate: string; linhas: Perda[] }>('/painel/perdas' + texto)
  const semRegistro = dados?.linhas.filter(x => x.semRegistroAtendimento) ?? []
  const colunas = ['Especialidade', 'Geres', 'Unidade', 'Oferta', 'Agendados',
    ...(visao !== 'secundaria' ? ['Perda primária'] : []), ...(visao !== 'primaria' ? ['Faltas', 'Perda secundária'] : [])]
  return <>
    <h1>Perdas primária e secundária</h1>
    <p className="subtitulo">Primária = vagas não agendadas ÷ ofertadas; secundária = faltas ÷ agendados (RN01).</p>
    <Falha erro={erro} tentar={recarregar} />
    <Carga ultima={dados?.ultimaCarga} />
    <Filtros campos={['item', 'geres', 'unidade', 'periodo']} acoes={<label>Visão<select value={visao}
      onChange={e => setVisao(e.target.value as typeof visao)}><option value="ambas">Ambas</option>
      <option value="primaria">Perda primária</option><option value="secundaria">Perda secundária</option></select></label>} />
    {semRegistro.length > 0 && <p className="aviso erro">Atenção: {semRegistro.map(x => x.unidade + ' (' + x.item + ')').join(', ')}{' '}
      sem registro de atendimento no período; a perda secundária pode estar distorcida (RN11).</p>}
    {dados && <p className="subtitulo">Período: {formatarCompetencia(dados.de)} a {formatarCompetencia(dados.ate)}</p>}
    <section>{!erro && <Tabela colunas={colunas} linhas={dados?.linhas.map(x => [x.item, x.geres, x.unidade, x.oferta, x.ocupacao,
      ...(visao !== 'secundaria' ? [percentual(x.perdaPrimaria)] : []),
      ...(visao !== 'primaria' ? [x.faltas, percentual(x.perdaSecundaria)] : [])])} />}</section>
  </>
}

// ---------- UC13 Consultar prazo e vagas livres ----------

export function ProjecaoDaFilaPage() {
  const { texto } = useFiltro()
  const { dados, erro, recarregar } = useDados<Painel>('/painel' + texto)
  return <>
    <h1>Projeção da fila</h1>
    <p className="subtitulo">Vagas livres = oferta − ocupação; crescimento = demanda − oferta; prazo realista = fila ÷ (oferta −
      demanda), só quando a oferta supera a demanda (RN01).</p>
    <Falha erro={erro} tentar={recarregar} />
    <Carga ultima={dados?.ultimaCarga} desatualizado={dados?.desatualizado} />
    <Filtros campos={['item', 'geres', 'unidade', 'competencia']} />
    <section>{!erro && <Tabela larga colunas={['Especialidade', 'Unidade', 'Fila', 'Demanda', 'Oferta', 'Vagas livres',
      'Crescimento mensal', 'Meses para zerar', 'Prazo realista']}
      linhas={dados?.indicadores.map(x => [x.item, x.unidade, x.fila, x.demanda, x.oferta, x.vagasLivres, x.crescimentoMensal,
        decimal(x.mesesParaZerar, 1),
        x.ofertaInsuficiente ? <span className="faixa faixa-vermelho">Oferta insuficiente</span>
          : x.prazoRealista === null ? 'N/A' : decimal(x.prazoRealista, 1) + ' meses'])} />}</section>
  </>
}
