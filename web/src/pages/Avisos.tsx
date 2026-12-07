import { api } from '../api/http'
import { Aviso, Situacao, Tabela, formatarData, useDados } from '../components/dados'

type Notificacao = { id: string; titulo: string; mensagem: string; criadaEm: string; lidaEm: string | null }

/** Avisos dentro do sistema para o perfil e território do usuário (AD12, P-C05); sem e-mail nem SMS. */
export function AvisosPage() {
  const { dados, erro, recarregar } = useDados<Notificacao[]>('/notificacoes')
  async function ler(id: string) {
    await api('/notificacoes/' + id + '/ler', {}).catch(() => undefined)
    recarregar()
  }
  return <><h1>Avisos</h1>
    <p className="subtitulo">Comunicações geradas pelo sistema para o seu perfil e território.</p>
    <Aviso erro={erro} />
    <section>{dados && dados.length === 0 ? <p className="vazio">Nenhum aviso.</p> :
      <Tabela colunas={['Recebido em', 'Assunto', 'Mensagem', 'Situação']}
        linhas={dados?.map(x => [formatarData(x.criadaEm), <strong>{x.titulo}</strong>, x.mensagem,
          x.lidaEm ? <Situacao valor="Lido" /> : <button className="secundario" onClick={() => void ler(x.id)}>Marcar como lido</button>])} />}
    </section></>
}
