import { useState, type FormEvent } from 'react'
import { api, consulta } from '../api/http'
import { Aviso, Tabela, formatarData, nomeEstado, useDados, type Catalogo, type Entrada, type Solicitacao } from '../components/dados'

export function SolicitacaoPage() {
  const { dados: catalogo, erro: erroCatalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const { dados, erro: erroLista, recarregar } = useDados<Solicitacao[]>('/solicitacoes')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)

  async function enviar(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const cmd = Object.fromEntries(new FormData(form))
    const rascunho = (event.nativeEvent as SubmitEvent).submitter?.getAttribute('value') === 'rascunho'
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/solicitacoes', { ...cmd, prioridade: Number(cmd.prioridade), rascunho, confirmarDuplicidade: cmd.confirmarDuplicidade === 'on' })
      form.reset()
      setSucesso(rascunho ? 'Rascunho salvo.' : 'Solicitação encaminhada à avaliação.')
      recarregar()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }

  return <><h1>Solicitações</h1><section><h2>Nova solicitação</h2>
    <Aviso erro={erro || erroCatalogo} sucesso={sucesso} />
    <form onSubmit={enviar}>
      <div className="campos">
        <label>Paciente fictício<select name="pacienteId" required><option value="">Selecione</option>
          {catalogo?.pacientes.map(x => <option key={x.id} value={x.id}>{x.nome} · {x.codigo}</option>)}</select></label>
        <label>Especialidade<select name="itemId" required><option value="">Selecione</option>
          {catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
        <label>Prioridade<select name="prioridade"><option value="1">1</option><option value="2">2</option><option value="3">3</option></select></label>
      </div>
      <label>Justificativa<textarea name="justificativa" required maxLength={500} /></label>
      <label>Dados clínicos fictícios<textarea name="dadosClinicos" required maxLength={2000} /></label>
      <label className="check"><input type="checkbox" name="confirmarDuplicidade" /> Confirmo o envio se houver outra solicitação em aberto</label>
      <div className="acoes"><button disabled={enviando}>Enviar para avaliação</button>
        <button disabled={enviando} className="secundario" value="rascunho" formNoValidate>Salvar rascunho</button></div>
    </form></section>
    <section><h2>Solicitações do município</h2><Aviso erro={erroLista} />
      {!erroLista && <Tabela colunas={['Paciente', 'Especialidade', 'Prioridade', 'Estado', 'Motivo']}
        linhas={dados?.map(x => [x.paciente, x.item, x.prioridade, nomeEstado(x.estado), x.motivo ?? '—'])} />}
    </section></>
}

type Pendente = { id: string; paciente: string; item: string; itemId: string; prioridade: number; justificativa: string;
  dadosClinicos: string; enviadaEm: string | null }
type HistoricoPaciente = { eventos: { estado: string; autor: string; instante: string; motivo: string | null }[];
  anteriores: { item: string; estado: string; motivo: string | null; inicio: string | null }[] }

/** UC25: pendentes por prioridade e tempo (RF36), filtros, histórico do paciente (A1) e decisão concorrente (E1). */
export function AvaliacaoPage() {
  const [filtro, setFiltro] = useState({ item: '', prioridade: '' })
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const { dados, erro: erroLista, recarregar } = useDados<Pendente[]>('/avaliacoes' + consulta(filtro))
  const [escolhida, setEscolhida] = useState<Pendente>()
  const [historico, setHistorico] = useState<HistoricoPaciente>()
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  function escolher(x: Pendente) { setEscolhida(x); setHistorico(undefined); setErro(''); setSucesso('') }
  async function verHistorico(id: string) {
    try { setHistorico(await api<HistoricoPaciente>('/avaliacoes/' + id + '/historico')) }
    catch (e) { setErro((e as Error).message) }
  }
  async function decidir(e: FormEvent<HTMLFormElement>, id: string) {
    e.preventDefault()
    const campos = Object.fromEntries(new FormData(e.currentTarget))
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/avaliacoes/' + id, campos)
      setEscolhida(undefined); setSucesso('Decisão registrada.')
    } catch (e) {
      setErro((e as Error).message)
      if ((e as Error).message.includes('já foi decidida')) setEscolhida(undefined)
    }
    finally { setEnviando(false); recarregar() }
  }

  return <><h1>Avaliação regulatória</h1><Aviso erro={erro || erroLista} sucesso={sucesso} />
    <section><div className="barra"><div><h2>Aguardando avaliação</h2>
      <p className="subtitulo">Ordenadas por prioridade clínica e tempo de espera.</p></div>
      <label>Especialidade<select value={filtro.item} onChange={e => setFiltro({ ...filtro, item: e.target.value })}>
        <option value="">Todas</option>{catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <label>Prioridade<select value={filtro.prioridade} onChange={e => setFiltro({ ...filtro, prioridade: e.target.value })}>
        <option value="">Todas</option><option value="3">3</option><option value="2">2</option><option value="1">1</option></select></label>
      <button className="secundario" onClick={recarregar}>Atualizar</button></div>
      {!erroLista && <Tabela colunas={['Paciente', 'Especialidade', 'Prioridade', 'Enviada em', 'Ação']}
      linhas={dados?.map(x => [x.paciente, x.item, x.prioridade, x.enviadaEm ? formatarData(x.enviadaEm) : '—',
        <button className="secundario" onClick={() => escolher(x)}>Avaliar</button>])} />}</section>
    {escolhida && <section><h2>{escolhida.paciente} · {escolhida.item}</h2>
      <dl><dt>Justificativa</dt><dd>{escolhida.justificativa}</dd><dt>Dados clínicos fictícios</dt><dd>{escolhida.dadosClinicos}</dd></dl>
      {!historico ? <button className="secundario" onClick={() => void verHistorico(escolhida.id)}>Consultar histórico do paciente</button>
        : <><h3>Histórico desta solicitação</h3>
          <Tabela colunas={['Estado', 'Autor', 'Data', 'Motivo']} linhas={historico.eventos.map(h =>
            [nomeEstado(h.estado), h.autor, formatarData(h.instante), h.motivo ?? '—'])} />
          <h3>Outras solicitações do paciente</h3>
          <Tabela colunas={['Especialidade', 'Estado', 'Início', 'Motivo']} linhas={historico.anteriores.map(h =>
            [h.item, nomeEstado(h.estado), h.inicio ? formatarData(h.inicio) : '—', h.motivo ?? '—'])} /></>}
      <form key={escolhida.id} onSubmit={e => void decidir(e, escolhida.id)}>
        <label>Decisão<select name="destino"><option value="Autorizada">Autorizar</option>
          <option value="Rejeitada">Rejeitar</option><option value="Retornada">Retornar</option></select></label>
        <label>Motivo (obrigatório ao rejeitar ou retornar)<textarea name="motivo" maxLength={500} /></label>
        <button disabled={enviando}>Registrar decisão</button>
      </form></section>}
  </>
}

export function FilaDePacientesPage() {
  const [item, setItem] = useState('')
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const { dados, erro, recarregar } = useDados<Entrada[]>('/fila?item=' + item)
  return <><h1>Fila de pacientes</h1><section>
    <div className="barra"><label>Especialidade<select value={item} onChange={e => setItem(e.target.value)}>
      <option value="">Todas</option>{catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <button className="secundario" onClick={recarregar}>Atualizar</button></div>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Protocolo', 'Especialidade', 'Município', 'Prioridade', 'Autorização']}
      linhas={dados?.map(x => [x.solicitacaoId.slice(0, 8), catalogo?.itens.find(i => i.id === x.itemId)?.nome,
        x.municipio, x.prioridade, formatarData(x.autorizadaEm)])} />}
  </section></>
}
