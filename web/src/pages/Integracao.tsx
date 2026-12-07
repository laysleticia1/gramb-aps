import { useState } from 'react'
import { api } from '../api/http'
import { Aviso, Situacao, Tabela, formatarData, nomeSync, useDados } from '../components/dados'

type Carga = { id: string; inicio: string; fim: string | null; resultado: 'Sucesso' | 'Parcial' | 'Falha'; volume: number;
  rejeitados: number; causa: string | null; autor: string; manual: boolean }
type Evento = { id: string; agendamentoId: string; operacao: string; inicial: string; proxima: string; falhas: number;
  situacao: string; ultimoErro: string | null }
type Integracao = { ultimaCargaValida: string | null; desatualizado: boolean; ultimaTentativa: Carga | null; cargas: Carga[];
  pendencias: Evento[]; outboxPendentes: number; outboxFalhos: number }
type Inconsistencia = { registro: string; campo: string; descricao: string }

const nomesResultado = { Sucesso: 'Sucesso', Parcial: 'Parcial (registros isolados)', Falha: 'Falha' }

/** UC09 para o Administrador: histórico de cargas (RF23), inconsistências (P-C09) e reprocessamentos (A1, R02). */
export function IntegracaoPage() {
  const { dados, erro: falha, recarregar } = useDados<Integracao>('/integracao')
  const [inconsistencias, setInconsistencias] = useState<{ carga: Carga; itens: Inconsistencia[] }>()
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)

  async function executar(acao: () => Promise<string>) {
    setErro(''); setSucesso(''); setEnviando(true)
    try { setSucesso(await acao()); recarregar() }
    catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }
  const reprocessarCarga = () => executar(async () => {
    const carga = await api<Carga>('/integracao/cargas', {})
    return carga.resultado === 'Falha' ? 'Reprocessamento registrado com falha: ' + carga.causa
      : `Carga ${nomesResultado[carga.resultado].toLowerCase()}: ${carga.volume} registro(s) aceitos, ${carga.rejeitados} isolado(s).`
  })
  const reprocessarOutbox = (id?: string) => executar(async () => {
    const r = await api<{ reprocessados: number }>('/integracao/outbox', { id: id ?? null })
    return r.reprocessados + ' evento(s) devolvido(s) à fila de sincronização.'
  })
  async function verInconsistencias(carga: Carga) {
    try { setInconsistencias({ carga, itens: await api<Inconsistencia[]>('/integracao/cargas/' + carga.id + '/inconsistencias') }) }
    catch (e) { setErro((e as Error).message) }
  }
  const falhou = dados?.ultimaTentativa?.resultado === 'Falha'

  return <>
    <h1>Integração com o CMCE</h1>
    <p className="subtitulo">Carga diária de madrugada; registros inválidos são isolados e o restante é aceito (P-C09).</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    {falhou && <p className="aviso erro">A última tentativa de carga falhou ({dados!.ultimaTentativa!.causa}). Os indicadores
      seguem com a última carga válida.</p>}
    {dados && <div className="cards">
      <article><span>Última carga válida</span><strong>{dados.ultimaCargaValida ? formatarData(dados.ultimaCargaValida) : '—'}</strong>
        {dados.desatualizado && <small>Dados desatualizados (RN05)</small>}</article>
      <article><span>Sincronizações pendentes</span><strong>{dados.outboxPendentes}</strong></article>
      <article><span>Sincronizações com falha</span><strong>{dados.outboxFalhos}</strong></article>
    </div>}
    <section><div className="barra"><div><h2>Histórico de cargas</h2></div>
      <button disabled={enviando} onClick={() => void reprocessarCarga()}>Reprocessar carga agora</button></div>
      {dados && <Tabela colunas={['Início', 'Fim', 'Resultado', 'Aceitos', 'Isolados', 'Origem', 'Causa / relatório']}
        linhas={dados.cargas.map(c => [formatarData(c.inicio), c.fim ? formatarData(c.fim) : '—',
          <span className={'faixa faixa-' + (c.resultado === 'Sucesso' ? 'verde' : c.resultado === 'Parcial' ? 'amarelo' : 'vermelho')}>
            {nomesResultado[c.resultado]}</span>, c.volume, c.rejeitados, c.manual ? 'Manual · ' + c.autor : 'Automática',
          c.rejeitados > 0 ? <button className="secundario" onClick={() => void verInconsistencias(c)}>Ver inconsistências</button>
            : c.causa ?? '—'])} />}
    </section>
    {inconsistencias && <section><h2>Inconsistências da carga de {formatarData(inconsistencias.carga.inicio)}</h2>
      <Tabela colunas={['Registro', 'Campo', 'Problema']} linhas={inconsistencias.itens.map(x => [x.registro, x.campo, x.descricao])} />
      <button className="secundario" onClick={() => setInconsistencias(undefined)}>Fechar relatório</button></section>}
    <section><div className="barra"><div><h2>Sincronização com o CMCE (Outbox)</h2>
      <p className="subtitulo">Após as tentativas automáticas, o evento fica com falha e pode ser reprocessado aqui.</p></div>
      <button className="secundario" disabled={enviando || !dados?.outboxFalhos} onClick={() => void reprocessarOutbox()}>
        Reprocessar todos com falha</button></div>
      {dados && <Tabela colunas={['Operação', 'Criado em', 'Tentativas', 'Situação', 'Último erro', 'Ação']}
        linhas={dados.pendencias.map(x => [x.operacao, formatarData(x.inicial), x.falhas, <Situacao valor={x.situacao} rotulo={nomeSync(x.situacao)} />, x.ultimoErro ?? '—',
          x.situacao === 'Falhou' ? <button className="secundario" disabled={enviando} onClick={() => void reprocessarOutbox(x.id)}>
            Reprocessar</button> : 'Próxima: ' + formatarData(x.proxima)])} />}
    </section>
  </>
}
