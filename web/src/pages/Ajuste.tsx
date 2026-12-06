import { useState, type FormEvent } from 'react'
import { api } from '../api/http'
import { Aviso, useDados, type Solicitacao } from '../components/dados'

export function AjusteDeSolicitacaoPage() {
  const { dados, erro: falhaLista, recarregar } = useDados<Solicitacao[]>('/solicitacoes')
  const [id, setId] = useState('')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)
  const editaveis = dados?.filter(x => x.estado === 'Rascunho' || x.estado === 'Retornada')
  const atual = editaveis?.find(x => x.id === id)

  async function ajustar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const campos = new FormData(e.currentTarget)
    const cancelar = (e.nativeEvent as SubmitEvent).submitter?.getAttribute('value') === 'cancelar'
    setErro(''); setSucesso(''); setEnviando(true)
    try {
      await api('/solicitacoes/' + id + '/ajustar', cancelar ? { cancelar: campos.get('motivo') } :
        { justificativa: campos.get('justificativa'), dadosClinicos: campos.get('dadosClinicos'),
          complemento: campos.get('complemento') || null, prioridade: Number(campos.get('prioridade')) })
      setId('')
      setSucesso(cancelar ? 'Solicitação cancelada.' : 'Solicitação encaminhada à avaliação.')
      recarregar()
    } catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }

  return <><h1>Ajustar solicitação</h1><section>
    <Aviso erro={erro || falhaLista} sucesso={sucesso} />
    <label>Solicitação<select value={id} onChange={e => setId(e.target.value)}>
      <option value="">Selecione</option>{editaveis?.map(x => <option key={x.id} value={x.id}>
        {x.paciente} · {x.item} · {x.estado}
      </option>)}</select></label>
    {editaveis?.length === 0 && <p className="vazio">Nenhum rascunho ou pedido retornado.</p>}
    {atual && <form key={atual.id} onSubmit={ajustar}>
      {atual.motivo && <p className="aviso">Motivo do retorno · {atual.motivo}</p>}
      <label>Justificativa<textarea name="justificativa" required maxLength={500} defaultValue={atual.justificativa} /></label>
      <label>Dados clínicos fictícios<textarea name="dadosClinicos" required maxLength={2000} defaultValue={atual.dadosClinicos} /></label>
      <label>Prioridade<select name="prioridade" defaultValue={atual.prioridade}><option value="1">1</option>
        <option value="2">2</option><option value="3">3</option></select></label>
      <label>Informação complementar pedida no retorno<textarea name="complemento" maxLength={2000} defaultValue={atual.complemento ?? ''}
        placeholder="Descreva o exame ou dado fictício solicitado pelo regulador" /></label>
      <button disabled={enviando}>Enviar para avaliação</button>
      {atual.estado === 'Retornada' && <>
        <label>Motivo do cancelamento<textarea name="motivo" maxLength={500} /></label>
        <button disabled={enviando} className="secundario" value="cancelar" formNoValidate>Cancelar solicitação</button>
      </>}
    </form>}
  </section></>
}
