import { useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api/http'
import { Aviso, Situacao, Tabela, formatarData, nomeSync, useDados, type Comprovante, type Entrada, type Fila, type Solicitacao, type Vaga } from '../components/dados'

export function MarcacaoPage() {
  const { dados: dadosFila, erro: erroFila, recarregar: atualizarFila } = useDados<Fila>('/fila?tamanho=200')
  const fila: Entrada[] | undefined = dadosFila?.entradas
  const { dados: vagas, erro: erroVagas, recarregar: atualizarVagas } = useDados<Vaga[]>('/agendas?apenasLivres=true')
  const { dados: solicitacoes } = useDados<Solicitacao[]>('/solicitacoes')
  const [solicitacaoId, setSolicitacaoId] = useState('')
  const [comprovante, setComprovante] = useState<Comprovante>()
  const [erro, setErro] = useState('')
  const [enviando, setEnviando] = useState(false)
  const entrada = fila?.find(x => x.solicitacaoId === solicitacaoId)

  async function marcar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    setErro(''); setComprovante(undefined); setEnviando(true)
    const form = e.currentTarget
    try {
      const resultado = await api<Comprovante>('/marcacoes', Object.fromEntries(new FormData(form)))
      setComprovante(resultado); setSolicitacaoId(''); form.reset()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false); atualizarFila(); atualizarVagas() }
  }

  return <><h1>Marcação</h1><section><h2>Reservar vaga</h2>
    <Aviso erro={erro || erroFila || erroVagas} sucesso={comprovante ? 'Marcação confirmada.' : ''} />
    {comprovante && <p>Situação no CMCE: <Situacao valor={comprovante.sincronizacao} rotulo={nomeSync(comprovante.sincronizacao)} /> ·{' '}
      <Link to={'/comprovantes?id=' + comprovante.id}>Abrir comprovante da marcação</Link></p>}
    <form onSubmit={marcar}>
      <label>Solicitação autorizada<select required name="solicitacaoId" value={solicitacaoId} onChange={e => setSolicitacaoId(e.target.value)}>
        <option value="">Selecione</option>{fila?.map(x => {
          const sol = solicitacoes?.find(s => s.id === x.solicitacaoId)
          return <option key={x.solicitacaoId} value={x.solicitacaoId}>
            {sol ? sol.paciente + ' · ' + sol.item : x.solicitacaoId.slice(0, 8)} · Prioridade {x.prioridade}
          </option>
        })}</select></label>
      <label>Vaga<select key={solicitacaoId} required name="vagaId"><option value="">Selecione</option>
        {vagas?.filter(v => v.itemId === entrada?.itemId && Date.parse(v.horario) > Date.now())
          .map(v => <option key={v.id} value={v.id}>{formatarData(v.horario)} · {v.unidade}</option>)}</select></label>
      <label>Justificativa para marcação fora da ordem<textarea name="motivo" maxLength={500} /></label>
      <button disabled={enviando || !entrada}>Confirmar marcação</button>
    </form></section></>
}

export function ComprovantePage() {
  const [params] = useSearchParams()
  const id = params.get('id')
  const { dados, erro } = useDados<Comprovante[]>('/comprovantes' + (id ? '?id=' + encodeURIComponent(id) : ''))
  return <><h1>Comprovantes</h1><section><Aviso erro={erro} />
    {id && dados?.length === 1 && dados[0].situacao !== 'Desmarcada' && <>
      <dl><dt>Local</dt><dd>{dados[0].unidade} · {dados[0].endereco ??
        <span className="aviso erro">Endereço da unidade não cadastrado: confirme o local com a unidade (E1).</span>}</dd>
        <dt>Orientações</dt><dd>{dados[0].orientacoes}</dd></dl>
      <button className="secundario sem-impressao" onClick={() => window.print()}>Imprimir comprovante</button></>}
    {!erro && <Tabela colunas={['Paciente', 'Especialidade', 'Unidade', 'Data e horário', 'Situação', 'CMCE']}
      linhas={dados?.map(x => [x.paciente, x.item, x.unidade, formatarData(x.horario),
        id ? <Situacao valor={x.situacao} /> : <Link to={'?id=' + x.id}><Situacao valor={x.situacao} /></Link>,
        <Situacao valor={x.sincronizacao} rotulo={nomeSync(x.sincronizacao)} />])} />}
  </section></>
}

export function DesmarcacaoPage() {
  const { dados, erro: falhaLista, recarregar } = useDados<Comprovante[]>('/comprovantes')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  async function desmarcar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = e.currentTarget
    const campos = new FormData(form)
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/marcacoes/' + campos.get('id') + '/desmarcar', { motivo: campos.get('motivo') })
      form.reset(); setSucesso('Marcação desfeita. A solicitação voltou à fila.'); recarregar()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }
  return <><h1>Desmarcação</h1><section><Aviso erro={erro || falhaLista} sucesso={sucesso} />
    <form onSubmit={desmarcar}>
      <label>Marcação ativa<select name="id" required><option value="">Selecione</option>
        {dados?.filter(x => x.situacao === 'Ativa').map(x => <option key={x.id} value={x.id}>
          {x.paciente} · {x.item} · {formatarData(x.horario)}</option>)}</select></label>
      <label>Motivo<textarea name="motivo" required maxLength={500} /></label>
      <button disabled={enviando}>Confirmar desmarcação</button>
    </form>
  </section></>
}

type MarcacaoDoDia = { id: string; paciente: string; item: string; horario: string; situacao: string;
  automatico: boolean; motivo: string | null; podeCorrigir: boolean }
type Resultado = { compareceu: '' | 'sim' | 'nao'; motivo: string }

/** UC35 (marcações do dia, registro individual ou em lote) e UC36 (falta, motivo e correção da falta automática). */
export function AtendimentoPage() {
  const hoje = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Recife' }).format(new Date())
  const [dia, setDia] = useState(hoje)
  const { dados, erro: falhaLista, recarregar } = useDados<MarcacaoDoDia[]>('/atendimentos?dia=' + dia)
  const [resultados, setResultados] = useState<Record<string, Resultado>>({})
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  const pendentes = dados?.filter(x => x.situacao === 'Ativa' && Date.parse(x.horario) <= Date.now()) ?? []
  const escolhidos = Object.entries(resultados).filter(([, r]) => r.compareceu)
  const alterar = (id: string, parte: Partial<Resultado>) =>
    setResultados(atual => ({ ...atual, [id]: { ...(atual[id] ?? { compareceu: '', motivo: '' }), ...parte } }))

  async function enviar(acao: () => Promise<unknown>, mensagem: string) {
    setErro(''); setSucesso(''); setEnviando(true)
    try { await acao(); setSucesso(mensagem); setResultados({}); recarregar() }
    catch (e) { setErro((e as Error).message) } // E2: o formulário não é perdido
    finally { setEnviando(false) }
  }
  const registrarLote = () => enviar(() => api('/atendimentos/lote', escolhidos.map(([id, r]) =>
    ({ id, compareceu: r.compareceu === 'sim', motivo: r.motivo || null }))), escolhidos.length + ' registro(s) gravado(s).')
  function corrigir(e: FormEvent<HTMLFormElement>, id: string) {
    e.preventDefault()
    const motivo = new FormData(e.currentTarget).get('motivo')
    void enviar(() => api('/atendimentos/' + id + '/corrigir', { motivo }), 'Falta automática corrigida para atendimento realizado.')
  }

  return <><h1>Atendimento</h1>
    <p className="subtitulo">Sem registro até 48 h após o horário, o sistema registra a falta automaticamente; a unidade pode corrigi-la.</p>
    <Aviso erro={erro || falhaLista} sucesso={sucesso} />
    <section><div className="barra"><div><h2>Marcações do dia</h2></div>
      <label>Dia<input type="date" value={dia} onChange={e => { setDia(e.target.value); setResultados({}) }} /></label>
      <button className="secundario" onClick={recarregar}>Atualizar</button></div>
      {!falhaLista && <Tabela colunas={['Paciente', 'Especialidade', 'Horário', 'Situação', 'Registro']}
        linhas={dados?.map(x => [x.paciente, x.item, formatarData(x.horario),
          <><Situacao valor={x.situacao} />{x.automatico && <small> · automática</small>}{x.motivo && <small> · {x.motivo}</small>}</>,
          pendentes.includes(x) ? <div className="registro">
            <select aria-label={'Resultado de ' + x.paciente} value={resultados[x.id]?.compareceu ?? ''}
              onChange={e => alterar(x.id, { compareceu: e.target.value as Resultado['compareceu'] })}>
              <option value="">Sem registro</option><option value="sim">Compareceu</option><option value="nao">Não compareceu</option></select>
            {resultados[x.id]?.compareceu === 'nao' && <input aria-label="Motivo da ausência" placeholder="Motivo, se conhecido"
              maxLength={500} value={resultados[x.id]?.motivo ?? ''} onChange={e => alterar(x.id, { motivo: e.target.value })} />}
          </div> : x.podeCorrigir ? <form className="registro" onSubmit={e => corrigir(e, x.id)}>
            <input name="motivo" required maxLength={500} placeholder="Motivo da correção" aria-label="Motivo da correção" />
            <button className="secundario" disabled={enviando}>Corrigir falta</button></form>
            : Date.parse(x.horario) > Date.now() && x.situacao === 'Ativa' ? 'Horário ainda não chegou' : '—'])} />}
      <div className="acoes"><button disabled={enviando || escolhidos.length === 0} onClick={() => void registrarLote()}>
        Registrar {escolhidos.length || ''} resultado(s)</button></div>
    </section>
  </>
}
