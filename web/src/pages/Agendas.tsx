import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/http'
import { Aviso, Situacao, Tabela, formatarCompetencia, formatarData, nomeSync, useDados, type Catalogo } from '../components/dados'

type Horario = { vagaId: string; horario: string; situacao: 'Disponivel' | 'Proposta' | 'Cancelada'; ocupada: boolean; paciente: string | null }
type Agenda = { id: string; itemId: string; item: string; competencia: string; unidade: string; geres: string; status: string;
  autor: string | null; enviadaEm: string | null; motivo: string | null; version: number; vagas: Horario[];
  sincronizacao: string | null; alteracoesPendentes: number }
type Afetado = { agendamentoId: string; vagaId: string; paciente: string; municipio: string; horario: string }

const nomesStatus: Record<string, string> = { Rascunho: 'Rascunho', Enviada: 'Enviada à Central', Aceita: 'Aceita', Devolvida: 'Devolvida' }
const nomesSituacao: Record<string, string> = { Disponivel: 'Disponível', Proposta: 'Proposta', Cancelada: 'Cancelada' }
const mesSeguinte = () => {
  const [ano, mes] = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Recife', year: 'numeric', month: '2-digit' })
    .format(new Date()).split('-').map(Number)
  return mes === 12 ? `${ano + 1}-01` : `${ano}-${String(mes + 1).padStart(2, '0')}`
}
/** Horário UTC da API → texto local de Recife para campos datetime-local. */
const paraLocal = (iso: string) => {
  const partes = Object.fromEntries(new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Recife', year: 'numeric', month: '2-digit',
    day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).formatToParts(new Date(iso)).map(p => [p.type, p.value]))
  return `${partes.year}-${partes.month}-${partes.day}T${partes.hour}:${partes.minute}`
}

function ListaDeHorarios({ horarios, alterar, mes }: { horarios: string[]; alterar: (h: string[]) => void; mes: string }) {
  return <div className="horarios">
    {horarios.map((h, i) => <div key={i} className="registro">
      <span className="linha">Linha {i + 1}</span>
      <input type="datetime-local" value={h} min={mes + '-01T00:00'} aria-label={'Vaga da linha ' + (i + 1)}
        onChange={e => alterar(horarios.map((x, j) => j === i ? e.target.value : x))} />
      <button type="button" className="secundario" onClick={() => alterar(horarios.filter((_, j) => j !== i))}>Remover</button></div>)}
    <button type="button" className="secundario" onClick={() => alterar([...horarios, mes + '-01T08:00'])}>Adicionar vaga</button>
  </div>
}

// ---------- UC15 Elaborar agenda (Operador da UE) ----------

export function ElaboracaoDeAgendaPage() {
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const [item, setItem] = useState('')
  const [mes, setMes] = useState(mesSeguinte())
  const { dados: modelo, erro: falha, recarregar } = useDados<{ agenda: Agenda | null; sugestaoMesAnterior: string[] }>(
    item ? `/agendas/modelo?item=${item}&competencia=${mes}-01` : '/autenticacao/sessao')
  const atual = item ? modelo : undefined
  const [horarios, setHorarios] = useState<string[]>([])
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  useEffect(() => { setHorarios(atual?.agenda?.vagas.map(v => paraLocal(v.horario)) ?? []) }, [atual])
  const editavel = !atual?.agenda || ['Rascunho', 'Devolvida'].includes(atual.agenda.status)

  async function gravar(enviar: boolean) {
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/agendas/elaboracao', { itemId: item, competencia: mes + '-01', horarios, enviar })
      setSucesso(enviar ? 'Agenda enviada à Central de Regulação.' : 'Rascunho salvo; ainda não visível à Central.')
      recarregar()
    } catch (e) { setErro((e as Error).message) } // E1 indica a linha; E2 mantém o rascunho
    finally { setEnviando(false) }
  }

  return <><h1>Elaborar agenda</h1>
    <p className="subtitulo">Informe, por item e mês, as vagas que a unidade oferece (RN12). Duplicidade e datas fora do mês são recusadas.</p>
    <Aviso erro={erro || (item ? falha : '')} sucesso={sucesso} />
    <section><div className="filtros">
      <label>Especialidade<select value={item} onChange={e => setItem(e.target.value)}><option value="">Selecione</option>
        {catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <label>Competência<input type="month" value={mes} onChange={e => setMes(e.target.value)} /></label></div>
      {atual?.agenda && <p>Situação: <Situacao valor={atual.agenda.status} rotulo={nomesStatus[atual.agenda.status]} />
        {atual.agenda.motivo && <> · motivo da devolução: {atual.agenda.motivo}</>}</p>}
      {atual && !editavel && <p className="aviso">Esta agenda já foi enviada. Para mudar vagas, use <Link to="/agendas/atualizacao">Atualizar agenda</Link>.</p>}
      {atual && editavel && <>
        <ListaDeHorarios horarios={horarios} alterar={setHorarios} mes={mes} />
        <div className="acoes">
          <button className="secundario" disabled={!atual.sugestaoMesAnterior.length}
            onClick={() => setHorarios(atual.sugestaoMesAnterior)}>Copiar mês anterior ({atual.sugestaoMesAnterior.length})</button>
          <button className="secundario" disabled={enviando} onClick={() => void gravar(false)}>Salvar rascunho</button>
          <button disabled={enviando || horarios.length === 0} onClick={() => void gravar(true)}>Enviar à Central</button>
        </div></>}
    </section></>
}

// ---------- UC16 Atualizar agenda (Operador da UE) ----------

export function AtualizacaoDeAgendaPage() {
  const { dados: agendas, erro: falha, recarregar } = useDados<Agenda[]>('/agendas/unidade')
  const [id, setId] = useState('')
  const agenda = agendas?.find(x => x.id === id && ['Enviada', 'Aceita'].includes(x.status))
  const [cancelar, setCancelar] = useState<string[]>([])
  const [alterar, setAlterar] = useState<Record<string, string>>({})
  const [incluir, setIncluir] = useState<string[]>([])
  const [motivo, setMotivo] = useState('')
  const [afetados, setAfetados] = useState<Afetado[]>()
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  useEffect(() => { setCancelar([]); setAlterar({}); setIncluir([]); setMotivo(''); setAfetados(undefined) }, [id])

  async function enviar(confirmarImpacto: boolean) {
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      const r = await api<{ aplicada: boolean; pendenteDeConferencia: boolean; afetados: Afetado[] }>(`/agendas/${id}/alteracoes`, {
        incluir, cancelar, motivo, confirmarImpacto,
        alterar: Object.entries(alterar).filter(([, h]) => h).map(([vagaId, horario]) => ({ vagaId, horario })) })
      if (!r.aplicada) { setAfetados(r.afetados); return } // A3: pede confirmação
      setSucesso(r.pendenteDeConferencia ? 'Alteração registrada e sinalizada à Central (UC18); vale após a aprovação.'
        : 'Alteração aplicada às vagas propostas.')
      setId(''); recarregar()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }

  return <><h1>Atualizar agenda</h1>
    <p className="subtitulo">Inclua, altere ou cancele vagas com motivo. Vagas com paciente marcado exigem confirmação (A3).</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    <section><label>Agenda<select value={id} onChange={e => setId(e.target.value)}><option value="">Selecione</option>
      {agendas?.filter(x => ['Enviada', 'Aceita'].includes(x.status)).map(x => <option key={x.id} value={x.id}>
        {x.item} · {formatarCompetencia(x.competencia)} · {nomesStatus[x.status]}{x.alteracoesPendentes ? ' · alteração pendente' : ''}</option>)}
    </select></label>
    {agenda && <>
      <Tabela colunas={['Horário', 'Situação', 'Paciente marcado', 'Cancelar', 'Novo horário']}
        linhas={agenda.vagas.filter(v => v.situacao !== 'Cancelada').map(v => [formatarData(v.horario), nomesSituacao[v.situacao],
          v.paciente ?? '—',
          <input type="checkbox" aria-label="Cancelar vaga" checked={cancelar.includes(v.vagaId)}
            onChange={e => setCancelar(e.target.checked ? [...cancelar, v.vagaId] : cancelar.filter(x => x !== v.vagaId))} />,
          <input type="datetime-local" aria-label="Novo horário" disabled={cancelar.includes(v.vagaId)} value={alterar[v.vagaId] ?? ''}
            onChange={e => setAlterar({ ...alterar, [v.vagaId]: e.target.value })} />])} />
      <h3>Incluir vagas</h3>
      <ListaDeHorarios horarios={incluir} alterar={setIncluir} mes={agenda.competencia.slice(0, 7)} />
      <label>Motivo da alteração<textarea required maxLength={500} value={motivo} onChange={e => setMotivo(e.target.value)} /></label>
      {afetados && <div className="aviso erro"><p>Pacientes marcados afetados — confirme para seguir; sem confirmação nada muda:</p>
        <ul>{afetados.map(a => <li key={a.agendamentoId}>{a.paciente} · {a.municipio} · {formatarData(a.horario)}</li>)}</ul>
        <button disabled={enviando} onClick={() => void enviar(true)}>Confirmar alteração</button>{' '}
        <button className="secundario" onClick={() => setAfetados(undefined)}>Não alterar</button></div>}
      {!afetados && <button disabled={enviando || !motivo.trim()} onClick={() => void enviar(false)}>Registrar alteração</button>}
    </>}</section></>
}

// ---------- UC17 Registrar agenda na regulação (Operador da Central) ----------

export function ConferenciaDeAgendasPage() {
  const { dados, erro: falha, recarregar } = useDados<Agenda[]>('/agendas/enviadas')
  const [aberta, setAberta] = useState<Agenda>()
  const [motivo, setMotivo] = useState('')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  async function decidir(acao: 'aceitar' | 'devolver') {
    setErro(''); setSucesso('')
    try {
      const r = await api<Agenda>(`/agendas/${aberta!.id}/${acao}`, { version: aberta!.version, motivo })
      setSucesso(acao === 'aceitar' ? `Agenda aceita; vagas disponíveis. CMCE: ${nomeSync(r.sincronizacao)}.` : 'Agenda devolvida à unidade.')
      setAberta(undefined); setMotivo(''); recarregar()
    } catch (e) { setErro((e as Error).message); recarregar() }
  }
  return <><h1>Conferir agendas</h1>
    <p className="subtitulo">Confira as agendas enviadas pelas unidades e registre-as na regulação (RF28).</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    <section>{dados && dados.length === 0 ? <p className="vazio">Nenhuma agenda aguardando conferência.</p> :
      <Tabela colunas={['Unidade', 'Especialidade', 'Competência', 'Vagas', 'Enviada em', 'Ação']}
        linhas={dados?.map(a => [a.unidade, a.item, formatarCompetencia(a.competencia), a.vagas.length,
          a.enviadaEm ? formatarData(a.enviadaEm) + ' · ' + a.autor : '—',
          <button className="secundario" onClick={() => setAberta(a)}>Conferir</button>])} />}</section>
    {aberta && <section><h2>{aberta.unidade} · {aberta.item} · {formatarCompetencia(aberta.competencia)}</h2>
      <Tabela colunas={['Horário', 'Situação']} linhas={aberta.vagas.map(v => [formatarData(v.horario), nomesSituacao[v.situacao]])} />
      <div className="acoes"><button onClick={() => void decidir('aceitar')}>Aceitar agenda</button></div>
      <label>Motivo da devolução<textarea maxLength={500} value={motivo} onChange={e => setMotivo(e.target.value)} /></label>
      <button className="secundario" disabled={!motivo.trim()} onClick={() => void decidir('devolver')}>Devolver à unidade</button>
    </section>}</>
}

// ---------- UC18 Registrar atualizações das agendas (Operador da Central) ----------

type Pendentes = { agenda: Agenda; alteracoes: { id: string; tipo: string; horarioAnterior: string | null; horarioNovo: string | null;
  motivo: string; autor: string; criadaEm: string }[]; afetados: Afetado[] }
const nomesTipo: Record<string, string> = { Inclusao: 'Inclusão', Alteracao: 'Alteração', Cancelamento: 'Cancelamento' }

export function AlteracoesDeAgendaPage() {
  const { dados, erro: falha, recarregar } = useDados<Pendentes[]>('/agendas/alteracoes')
  const [motivo, setMotivo] = useState<Record<string, string>>({})
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  async function decidir(p: Pendentes, acao: 'aprovar' | 'devolver') {
    setErro(''); setSucesso('')
    try {
      const r = await api<Afetado[] | undefined>(`/agendas/${p.agenda.id}/alteracoes/${acao}`,
        { version: p.agenda.version, motivo: motivo[p.agenda.id] ?? null })
      setSucesso(acao === 'devolver' ? 'Alteração devolvida à unidade; as vagas não mudaram.'
        : r && r.length ? `Alteração aprovada. ${r.length} paciente(s) encaminhado(s) à realocação.` : 'Alteração aprovada; vagas atualizadas.')
      recarregar()
    } catch (e) { setErro((e as Error).message); recarregar() } // E2: recarrega para nova conferência
  }
  return <><h1>Alterações de agenda</h1>
    <p className="subtitulo">Confira as alterações sinalizadas pelas unidades; pacientes afetados seguem para a realocação (UC34).</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    {sucesso.includes('realocação') && <p><Link to="/realocacao">Ir para a realocação de pacientes</Link></p>}
    {dados && dados.length === 0 && <section><p className="vazio">Nenhuma alteração pendente.</p></section>}
    {dados?.map(p => <section key={p.agenda.id}><h2>{p.agenda.unidade} · {p.agenda.item} · {formatarCompetencia(p.agenda.competencia)}</h2>
      <Tabela colunas={['Tipo', 'Horário anterior', 'Novo horário', 'Motivo', 'Autor']}
        linhas={p.alteracoes.map(a => [nomesTipo[a.tipo], a.horarioAnterior ? formatarData(a.horarioAnterior) : '—',
          a.horarioNovo ? formatarData(a.horarioNovo) : '—', a.motivo, a.autor])} />
      {p.afetados.length > 0 ? <p className="aviso erro">Pacientes marcados afetados: {p.afetados.map(a =>
        `${a.paciente} (${a.municipio}, ${formatarData(a.horario)})`).join('; ')}</p> : <p className="subtitulo">Sem pacientes afetados.</p>}
      <div className="acoes"><button onClick={() => void decidir(p, 'aprovar')}>Aprovar e atualizar vagas</button></div>
      <label>Motivo da devolução<textarea maxLength={500} value={motivo[p.agenda.id] ?? ''}
        onChange={e => setMotivo({ ...motivo, [p.agenda.id]: e.target.value })} /></label>
      <button className="secundario" disabled={!motivo[p.agenda.id]?.trim()} onClick={() => void decidir(p, 'devolver')}>Devolver à unidade</button>
    </section>)}</>
}

// ---------- UC34 Realocar pacientes (Operador da Central) ----------

type Realocacao = { agendamentoId: string; paciente: string; municipio: string; item: string; unidade: string; horarioAnterior: string;
  sugestoes: { vagaId: string; horario: string; unidade: string }[] }

export function RealocacaoPage() {
  const { dados, erro: falha, recarregar } = useDados<Realocacao[]>('/realocacoes')
  const [escolha, setEscolha] = useState<Record<string, string>>({})
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  async function executar(acao: () => Promise<unknown>, mensagem: string) {
    setErro(''); setSucesso('')
    try { await acao(); setSucesso(mensagem) }
    catch (e) { setErro((e as Error).message) }
    finally { recarregar() } // E1: recarrega as sugestões
  }
  return <><h1>Realocar pacientes</h1>
    <p className="subtitulo">Pacientes afetados por alteração de agenda: escolha uma vaga equivalente ou devolva à fila (RN10).</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    {dados && dados.length === 0 && <section><p className="vazio">Nenhum paciente aguardando realocação.</p></section>}
    {dados?.map(r => <section key={r.agendamentoId}><h2>{r.paciente} · {r.item}</h2>
      <p className="subtitulo">{r.municipio} · marcação anterior em {formatarData(r.horarioAnterior)} ({r.unidade})</p>
      {r.sugestoes.length === 0 ? <p className="aviso erro">Sem vaga equivalente disponível.</p> :
        <div className="horarios">{r.sugestoes.map(s => <label key={s.vagaId} className="check">
          <input type="radio" name={'vaga-' + r.agendamentoId} checked={escolha[r.agendamentoId] === s.vagaId}
            onChange={() => setEscolha({ ...escolha, [r.agendamentoId]: s.vagaId })} />{formatarData(s.horario)} · {s.unidade}</label>)}</div>}
      <div className="acoes">
        <button disabled={!escolha[r.agendamentoId]} onClick={() => void executar(() =>
          api('/realocacoes/' + r.agendamentoId, { vagaId: escolha[r.agendamentoId] }),
          'Paciente realocado; novo comprovante disponível e secretaria avisada.')}>Realocar</button>
        <button className="secundario" onClick={() => void executar(() => api('/realocacoes/' + r.agendamentoId + '/fila', {}),
          'Paciente devolvido à fila com a autorização original.')}>Devolver à fila</button></div>
    </section>)}</>
}
