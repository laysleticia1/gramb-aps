import { useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api/http'
import { Aviso, Tabela, formatarData, nomeEstado, useDados, type Comprovante, type Entrada, type Solicitacao, type Vaga } from '../components/dados'

export function MarcacaoPage() {
  const { dados: fila, erro: erroFila, recarregar: atualizarFila } = useDados<Entrada[]>('/fila')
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
    {comprovante && <p><Link to={'/comprovantes?id=' + comprovante.id}>Abrir comprovante da marcação</Link></p>}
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
    {id && dados?.length === 1 && dados[0].situacao !== 'Desmarcada' &&
      <button className="secundario sem-impressao" onClick={() => window.print()}>Imprimir comprovante</button>}
    {!erro && <Tabela colunas={['Paciente', 'Especialidade', 'Unidade', 'Data e horário', 'Situação']}
      linhas={dados?.map(x => [x.paciente, x.item, x.unidade, formatarData(x.horario),
        id ? nomeEstado(x.situacao) : <Link to={'?id=' + x.id}>{nomeEstado(x.situacao)}</Link>])} />}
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

export function AtendimentoPage() {
  const { dados, erro: falhaLista, recarregar } = useDados<Comprovante[]>('/comprovantes')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  async function registrar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = e.currentTarget
    const campos = new FormData(form)
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/atendimentos/' + campos.get('id'), { compareceu: campos.get('compareceu') === 'sim' })
      form.reset(); setSucesso('Atendimento atualizado.'); recarregar()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }

  return <><h1>Atendimento</h1><Aviso erro={erro || falhaLista} sucesso={sucesso} />
    <section><form onSubmit={registrar}>
      <label>Marcação<select name="id" required><option value="">Selecione</option>
        {dados?.filter(x => x.situacao === 'Ativa' && Date.parse(x.horario) <= Date.now()).map(x =>
          <option key={x.id} value={x.id}>{x.paciente} · {formatarData(x.horario)}</option>)}</select></label>
      <label>Resultado<select name="compareceu"><option value="sim">Compareceu</option><option value="nao">Não compareceu</option></select></label>
      <button disabled={enviando}>Registrar resultado</button>
    </form></section><section><h2>Marcações da unidade</h2>
      {!falhaLista && <Tabela colunas={['Paciente', 'Especialidade', 'Horário', 'Situação']}
        linhas={dados?.map(x => [x.paciente, x.item, formatarData(x.horario), nomeEstado(x.situacao)])} />}
    </section>
  </>
}
