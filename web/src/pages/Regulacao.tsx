import { useState, type FormEvent } from 'react'
import { api, consulta } from '../api/http'
import { Aviso, Situacao, Tabela, decimal, formatarData, useDados, type Catalogo, type Fila, type Sessao, type Solicitacao } from '../components/dados'

type Paciente = { id: string; codigo: string; nome: string; cns: string | null; cpf: string | null }

/** UC23 passos 1–2 e A1: busca pelo CNS ou CPF fictício e, se não encontrar, cadastro com os dados mínimos. */
function BuscaDePaciente({ escolher }: { escolher: (p: Paciente) => void }) {
  const [documento, setDocumento] = useState('')
  const [naoEncontrado, setNaoEncontrado] = useState(false)
  const [erro, setErro] = useState('')
  async function buscar() {
    setErro(''); setNaoEncontrado(false)
    try { escolher(await api<Paciente>('/solicitacoes/pacientes?documento=' + encodeURIComponent(documento))) }
    catch (e) {
      const mensagem = (e as Error).message
      if (mensagem.includes('não encontrado')) setNaoEncontrado(true); else setErro(mensagem)
    }
  }
  async function cadastrar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const campos = Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>
    setErro('')
    try { escolher(await api<Paciente>('/solicitacoes/pacientes', { nome: campos.nome, cns: campos.cns || null, cpf: campos.cpf || null })); setNaoEncontrado(false) }
    catch (e) { setErro((e as Error).message) }
  }
  return <div>
    <div className="filtros"><label>CNS ou CPF fictício<input value={documento} onChange={e => setDocumento(e.target.value)}
      placeholder="Ex.: 000000000000001" /></label>
      <button type="button" className="secundario" disabled={!documento} onClick={() => void buscar()}>Buscar paciente</button></div>
    <Aviso erro={erro} />
    {naoEncontrado && <form className="cadastro" onSubmit={cadastrar}>
      <p className="aviso">Paciente não encontrado no seu município. Cadastre com os dados mínimos (só dados fictícios).</p>
      <div className="campos"><label>Nome<input name="nome" required maxLength={120} /></label>
        <label>CNS fictício (começa com 000)<input name="cns" defaultValue={documento.replace(/\D/g, '').length === 15 ? documento : ''} /></label>
        <label>CPF fictício (dígito inválido)<input name="cpf" defaultValue={documento.replace(/\D/g, '').length === 11 ? documento : ''} /></label></div>
      <button className="secundario">Cadastrar paciente</button></form>}
  </div>
}

export function SolicitacaoPage() {
  const { dados: catalogo, erro: erroCatalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const { dados, erro: erroLista, recarregar } = useDados<Solicitacao[]>('/solicitacoes')
  const [paciente, setPaciente] = useState<Paciente>()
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
      form.reset(); setPaciente(undefined)
      setSucesso(rascunho ? 'Rascunho salvo.' : 'Solicitação encaminhada à avaliação.')
      recarregar()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }

  return <><h1>Solicitações</h1><section><h2>Nova solicitação</h2>
    <Aviso erro={erro || erroCatalogo} sucesso={sucesso} />
    <BuscaDePaciente escolher={p => setPaciente(p)} />
    <form onSubmit={enviar}>
      <div className="campos">
        <label>Paciente fictício<select name="pacienteId" required value={paciente?.id ?? ''}
          onChange={e => setPaciente(catalogo?.pacientes.find(x => x.id === e.target.value) as Paciente | undefined)}>
          <option value="">Selecione um paciente</option>
          {paciente && !catalogo?.pacientes.some(x => x.id === paciente.id) &&
            <option value={paciente.id}>{paciente.nome} · {paciente.codigo}</option>}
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
        linhas={dados?.map(x => [x.paciente, x.item, x.prioridade, <Situacao valor={x.estado} />, x.motivo ?? '—'])} />}
    </section></>
}

type Pendente = { id: string; paciente: string; item: string; itemId: string; prioridade: number; justificativa: string;
  dadosClinicos: string; enviadaEm: string | null; complemento: string | null }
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
    const campos = Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/avaliacoes/' + id, { destino: campos.destino, motivo: campos.motivo || null,
        prioridade: campos.destino === 'Autorizada' ? Number(campos.prioridade) : null })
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
      <dl><dt>Justificativa</dt><dd>{escolhida.justificativa}</dd><dt>Dados clínicos fictícios</dt><dd>{escolhida.dadosClinicos}</dd>
        {escolhida.complemento && <><dt>Complemento enviado pela secretaria</dt><dd>{escolhida.complemento}</dd></>}</dl>
      {!historico ? <button className="secundario" onClick={() => void verHistorico(escolhida.id)}>Consultar histórico do paciente</button>
        : <><h3>Histórico desta solicitação</h3>
          <Tabela colunas={['Estado', 'Autor', 'Data', 'Motivo']} linhas={historico.eventos.map(h =>
            [<Situacao valor={h.estado} />, h.autor, formatarData(h.instante), h.motivo ?? '—'])} />
          <h3>Outras solicitações do paciente</h3>
          <Tabela colunas={['Especialidade', 'Estado', 'Início', 'Motivo']} linhas={historico.anteriores.map(h =>
            [h.item, <Situacao valor={h.estado} />, h.inicio ? formatarData(h.inicio) : '—', h.motivo ?? '—'])} /></>}
      <form key={escolhida.id} onSubmit={e => void decidir(e, escolhida.id)}>
        <div className="campos"><label>Decisão<select name="destino"><option value="Autorizada">Autorizar</option>
          <option value="Rejeitada">Rejeitar</option><option value="Retornada">Retornar</option></select></label>
          <label>Prioridade ao autorizar<select name="prioridade" defaultValue={escolhida.prioridade}>
            <option value="3">3</option><option value="2">2</option><option value="1">1</option></select></label></div>
        <label>Motivo (obrigatório ao rejeitar ou retornar) ou observação ao agendador<textarea name="motivo" maxLength={500} /></label>
        <button disabled={enviando}>Registrar decisão</button>
      </form></section>}
  </>
}

type ResumoFila = { item: string; municipio: string; total: number; tempoMedioDias: number; prioridade3: number;
  prioridade2: number; prioridade1: number }

/** UC29: fila no escopo do perfil (RF16, RF40) com filtros e paginação; o gestor vê só a visão agregada (A1, D10). */
export function FilaDePacientesPage() {
  const { dados: sessao } = useDados<Sessao>('/autenticacao/sessao')
  if (!sessao) return <p role="status">Carregando…</p>
  return sessao.perfil === 'GestorGramb' || sessao.perfil === 'GestorGeres' ? <ResumoDaFila /> : <ListaDaFila />
}

function ListaDaFila() {
  const [filtro, setFiltro] = useState({ item: '', prioridade: '', municipio: '', pagina: '1', tamanho: '25' })
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const { dados, erro, recarregar } = useDados<Fila>('/fila' + consulta(filtro))
  const alterar = (campo: keyof typeof filtro) => (e: { target: { value: string } }) =>
    setFiltro({ ...filtro, [campo]: e.target.value, pagina: campo === 'pagina' ? e.target.value : '1' })
  const paginas = dados ? Math.max(1, Math.ceil(dados.total / dados.tamanho)) : 1
  return <><h1>Fila de pacientes</h1>
    <p className="subtitulo">Ordem da RN08: prioridade clínica, tempo desde a autorização e ordem de entrada.</p>
    <section><div className="filtros" role="search">
      <label>Especialidade<select value={filtro.item} onChange={alterar('item')}><option value="">Todas</option>
        {catalogo?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <label>Prioridade<select value={filtro.prioridade} onChange={alterar('prioridade')}><option value="">Todas</option>
        <option value="3">3</option><option value="2">2</option><option value="1">1</option></select></label>
      <label>Município<select value={filtro.municipio} onChange={alterar('municipio')}><option value="">Todos do meu escopo</option>
        {dados?.municipios.map(m => <option key={m} value={m}>{m}</option>)}</select></label>
      <button className="secundario" onClick={recarregar}>Atualizar</button></div>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Posição', 'Protocolo', 'Especialidade', 'Município', 'Prioridade', 'Autorização', 'Espera']}
      linhas={dados?.entradas.map(x => [decimal(x.posicao, 0) + 'º', x.protocolo, x.item, x.municipio, x.prioridade,
        formatarData(x.autorizadaEm), decimal(x.esperaDias, 0) + ' dia(s)'])} />}
    {dados && dados.total > 0 && <div className="acoes">
      <button className="secundario" disabled={dados.pagina <= 1}
        onClick={() => setFiltro({ ...filtro, pagina: String(dados.pagina - 1) })}>Anterior</button>
      <span>Página {decimal(dados.pagina, 0)} de {decimal(paginas, 0)} · {decimal(dados.total, 0)} na fila</span>
      <button className="secundario" disabled={dados.pagina >= paginas}
        onClick={() => setFiltro({ ...filtro, pagina: String(dados.pagina + 1) })}>Próxima</button></div>}
  </section></>
}

function ResumoDaFila() {
  const [item, setItem] = useState('')
  const { dados: opcoes } = useDados<{ itens: { id: string; nome: string }[] }>('/painel/opcoes')
  const { dados, erro, recarregar } = useDados<ResumoFila[]>('/fila/resumo' + consulta({ item }))
  return <><h1>Fila de pacientes</h1>
    <p className="subtitulo">Resumo das solicitações locais que aguardam marcação, sem dados pessoais.
      A fila agregada do painel pode incluir dados do CMCE simulado.</p>
    <section><div className="filtros" role="search">
      <label>Especialidade<select value={item} onChange={e => setItem(e.target.value)}><option value="">Todas</option>
        {opcoes?.itens.map(x => <option key={x.id} value={x.id}>{x.nome}</option>)}</select></label>
      <button className="secundario" onClick={recarregar}>Atualizar</button></div>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Especialidade', 'Município', 'Na fila', 'Tempo médio (dias)',
      'Prioridade 3', 'Prioridade 2', 'Prioridade 1']}
      linhas={dados?.map(x => [x.item, x.municipio, x.total, x.tempoMedioDias, x.prioridade3, x.prioridade2, x.prioridade1])} />}
  </section></>
}
