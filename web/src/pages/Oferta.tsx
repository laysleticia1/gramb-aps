import { useEffect, useState } from 'react'
import { api, consulta } from '../api/http'
import { Aviso, Situacao, Tabela, formatarCompetencia, formatarData, useDados, type Catalogo, type Vaga } from '../components/dados'

export function AgendasPage() {
  const [livres, setLivres] = useState(false)
  const { dados, erro } = useDados<Vaga[]>('/agendas?apenasLivres=' + livres)
  return <><h1>Agendas</h1><section>
    <label className="check"><input type="checkbox" checked={livres} onChange={e => setLivres(e.target.checked)} />Somente vagas livres</label>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Especialidade', 'Unidade', 'Horário', 'Situação']}
      linhas={dados?.map(x => [x.item, x.unidade, formatarData(x.horario), <Situacao valor={x.ocupada ? 'Ocupada' : 'Disponivel'} rotulo={x.ocupada ? 'Ocupada' : 'Livre'} />])} />}
  </section></>
}

type LinhaCota = { territorio: string; quantidade: number; proposta: number | null; usadas: number; anterior: number;
  demanda: number; distribuido: number }
type Liberacao = { oferta: number; liberado: number; saldo: number; linhas: LinhaCota[] }
type Distribuicao = { geres: string; cotaGeres: number; distribuido: number; saldo: number; linhas: LinhaCota[] }

const mesAtual = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Recife', year: 'numeric', month: '2-digit' }).format(new Date())

/** Editor comum do UC19 e do UC20: soma em tempo real (RN07), período anterior (A1), rascunho (A2) e confirmação. */
function EditorDeCotas<T extends { linhas: LinhaCota[] }>({ titulo, descricao, recurso, limite, rotuloLimite, territorio, extras, resumo }: {
  titulo: string; descricao: string; recurso: string; limite: (d: T) => number; rotuloLimite: string; territorio: string
  extras?: (l: LinhaCota) => (string | number)[]; resumo: (d: T) => [string, string | number][]
}) {
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const [item, setItem] = useState('')
  const [mes, setMes] = useState(mesAtual())
  const caminho = item ? `/cotas/${recurso}?item=${item}&competencia=${mes}-01` : ''
  const { dados, erro: falha, recarregar } = useDados<T>(caminho || '/cotas')
  const atual = item ? dados : undefined
  const [valores, setValores] = useState<Record<string, number>>({})
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  useEffect(() => {
    setValores(Object.fromEntries((atual?.linhas ?? []).map(l => [l.territorio, l.proposta ?? l.quantidade])))
  }, [atual])
  const soma = Object.values(valores).reduce((n, v) => n + (Number.isFinite(v) ? v : 0), 0)
  const teto = atual ? limite(atual) : 0

  async function gravar(rascunho: boolean) {
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/cotas/' + recurso, { itemId: item, competencia: mes + '-01', rascunho,
        linhas: Object.entries(valores).map(([territorio, quantidade]) => ({ territorio, quantidade })) })
      setSucesso(rascunho ? 'Rascunho salvo; os saldos oficiais não mudaram.' : 'Cotas gravadas, auditadas e disponibilizadas.')
      recarregar()
    } catch (e) { setErro((e as Error).message) } // E2: as cotas anteriores permanecem
    finally { setEnviando(false) }
  }

  return <><h1>{titulo}</h1><p className="subtitulo">{descricao}</p>
    <Aviso erro={erro || (item ? falha : '')} sucesso={sucesso} />
    <section><div className="filtros">
      <label>Especialidade<select value={item} onChange={e => { setItem(e.target.value); setSucesso('') }}><option value="">Selecione</option>
        {catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <label>Competência<input type="month" value={mes} onChange={e => setMes(e.target.value)} /></label>
    </div>
    {!item && <p className="vazio">Escolha a especialidade e o período.</p>}
    {atual && <>
      <div className="cards">{resumo(atual).map(([nome, valor]) => <article key={nome}><span>{nome}</span><strong>{valor}</strong></article>)}</div>
      {soma > teto && <p className="aviso erro">A soma ({soma}) excede {rotuloLimite} ({teto}) em {soma - teto} vaga(s) (RN07).</p>}
      <Tabela colunas={[territorio, 'Cota vigente', 'Rascunho', 'Usadas', 'Período anterior', ...(extras ? ['Demanda'] : ['Distribuído']), 'Nova cota']}
        linhas={atual.linhas.map(l => [l.territorio, l.quantidade, l.proposta ?? '—', l.usadas, l.anterior,
          ...(extras ? extras(l) : [l.distribuido]),
          <input type="number" min={0} aria-label={'Cota de ' + l.territorio} value={valores[l.territorio] ?? 0}
            onChange={e => setValores({ ...valores, [l.territorio]: Number(e.target.value) })} style={{ maxWidth: 110 }} />])} />
      <div className="acoes">
        <button className="secundario" onClick={() => setValores(Object.fromEntries(atual.linhas.map(l => [l.territorio, l.anterior])))}>
          Usar período anterior</button>
        <button className="secundario" disabled={enviando} onClick={() => void gravar(true)}>Salvar rascunho</button>
        <button disabled={enviando || soma > teto} onClick={() => void gravar(false)}>Confirmar</button>
      </div></>}
    </section></>
}

/** UC19: o Gestor GRAMB libera a cota de cada Geres por item e período (RF30). */
export function LiberacaoDeCotasPage() {
  return <EditorDeCotas<Liberacao> titulo="Liberar cotas às Geres" recurso="liberacao" territorio="Geres"
    descricao="A soma das cotas das Geres não pode exceder a oferta do item no período (RN07)."
    limite={d => d.oferta} rotuloLimite="a oferta"
    resumo={d => [['Oferta do item', d.oferta], ['Liberado', d.liberado], ['Saldo da oferta', d.saldo]]} />
}

/** UC20: o Gestor Geres distribui a cota da sua Geres entre os municípios da região (RF31, RF16). */
export function DistribuicaoDeCotasPage() {
  return <EditorDeCotas<Distribuicao> titulo="Distribuir cotas aos municípios" recurso="distribuicao" territorio="Município"
    descricao="A soma dos municípios não pode exceder a cota da sua Geres (RN07); municípios de outra Geres são recusados."
    limite={d => d.cotaGeres} rotuloLimite="a cota da Geres" extras={l => [l.demanda]}
    resumo={d => [['Cota da Geres', d.cotaGeres], ['Distribuído', d.distribuido], ['Saldo da Geres', d.saldo]]} />
}

type Saldo = { territorio: string; geres: string; regional: boolean; quantidade: number; usadas: number; disponivel: number }

/** UC22: o Gestor GRAMB remaneja saldo não usado (RF33, RN07); o Gestor Geres só sugere (A1, P-C12). */
export function RemanejamentoPage() {
  const { dados: sessao } = useDados<{ perfil: string }>('/autenticacao/sessao')
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const [item, setItem] = useState('')
  const [mes, setMes] = useState(mesAtual())
  const { dados: saldos, erro: falha, recarregar } = useDados<Saldo[]>(
    item ? `/cotas/remanejamento?item=${item}&competencia=${mes}-01` : '/autenticacao/sessao')
  const lista = item ? saldos : undefined
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  const gramb = sessao?.perfil === 'GestorGramb'

  async function enviar(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = e.currentTarget
    const campos = Object.fromEntries(new FormData(form)) as Record<string, string>
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/cotas/remanejamento' + (gramb ? '' : '/sugestao'), { itemId: item, competencia: mes + '-01',
        origem: campos.origem, destino: campos.destino, quantidade: Number(campos.quantidade), justificativa: campos.justificativa })
      setSucesso(gramb ? 'Remanejamento gravado; os gestores das Geres envolvidas foram avisados.'
        : 'Sugestão enviada ao Gestor GRAMB.')
      form.reset(); recarregar()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }
  const territorios = (lista ?? []).map(x => x.territorio)
  const destinos = [...new Set([...territorios, 'Geres Demonstração', 'Geres Demonstração II', 'Município Demonstração',
    'Município Demonstração B', 'Município Demonstração II'])]

  return <><h1>Remanejar vagas disponíveis</h1>
    <p className="subtitulo">{gramb ? 'Transfira cota não usada entre Geres ou entre municípios; o total do item é preservado.'
      : 'Sugira um remanejamento; o Gestor GRAMB aprova e executa.'}</p>
    <Aviso erro={erro || (item ? falha : '')} sucesso={sucesso} />
    <section><div className="filtros">
      <label>Especialidade<select value={item} onChange={e => setItem(e.target.value)}><option value="">Selecione</option>
        {catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <label>Competência<input type="month" value={mes} onChange={e => setMes(e.target.value)} /></label></div>
      {lista && <Tabela colunas={['Território', 'Nível', 'Cota', gramb ? 'Distribuída / usada' : 'Usada', 'Disponível']}
        linhas={lista.map(x => [x.territorio, x.regional ? 'Geres' : 'Município (' + x.geres + ')', x.quantidade, x.usadas, x.disponivel])} />}
    </section>
    {lista && <section><h2>{gramb ? 'Remanejar' : 'Sugerir remanejamento'}</h2><form onSubmit={enviar}>
      <div className="campos">
        <label>Origem<select name="origem" required><option value="">Selecione</option>
          {lista.filter(x => x.disponivel > 0).map(x => <option key={x.territorio} value={x.territorio}>{x.territorio} ({x.disponivel} disponíveis)</option>)}</select></label>
        <label>Destino<select name="destino" required><option value="">Selecione</option>
          {destinos.map(t => <option key={t} value={t}>{t}</option>)}</select></label>
        <label>Quantidade<input name="quantidade" type="number" min={1} required /></label>
      </div>
      <label>Justificativa<textarea name="justificativa" required maxLength={500} /></label>
      <button disabled={enviando}>{gramb ? 'Confirmar remanejamento' : 'Enviar sugestão'}</button>
    </form></section>}
  </>
}

type Cota = { item: string; itemId: string; municipio: string | null; geres: string; competencia: string;
  quantidade: number; usadas: number; saldo: number }
type Cotas = { ultimaSincronizacao: string | null; desatualizada: boolean; competencias: string[]; territorios: string[]; cotas: Cota[] }

/** UC21: cota, uso e saldo no escopo do perfil, com filtros de item, período e território (RF32, RF16). */
export function ConsultaDeCotasPage() {
  const [filtro, setFiltro] = useState({ item: '', competencia: '', territorio: '' })
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const { dados, erro } = useDados<Cotas>('/cotas' + consulta(filtro))
  const alterar = (campo: keyof typeof filtro) => (e: { target: { value: string } }) => setFiltro({ ...filtro, [campo]: e.target.value })
  return <><h1>Cotas</h1>
    {dados?.ultimaSincronizacao && <p className="subtitulo">Última sincronização com o CMCE: {formatarData(dados.ultimaSincronizacao)}</p>}
    {dados?.desatualizada && <p className="aviso erro">Dados do CMCE indisponíveis ou desatualizados: exibindo a última sincronização.</p>}
    <section><div className="filtros" role="search">
      <label>Especialidade<select value={filtro.item} onChange={alterar('item')}><option value="">Todas</option>
        {catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <label>Competência<select value={filtro.competencia} onChange={alterar('competencia')}><option value="">Todas</option>
        {dados?.competencias.map(c => <option key={c} value={c}>{formatarCompetencia(c)}</option>)}</select></label>
      <label>Território<select value={filtro.territorio} onChange={alterar('territorio')}><option value="">Todos do meu escopo</option>
        {dados?.territorios.map(t => <option key={t} value={t}>{t}</option>)}</select></label>
      <button type="button" className="secundario" onClick={() => setFiltro({ item: '', competencia: '', territorio: '' })}>Limpar filtros</button>
    </div>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Especialidade', 'Geres', 'Município', 'Competência', 'Cota', 'Utilizadas', 'Saldo']}
      linhas={dados?.cotas.map(x => [x.item, x.geres, x.municipio ?? 'Cota regional', formatarCompetencia(x.competencia),
        x.quantidade, x.usadas, x.saldo])} />}
  </section></>
}
