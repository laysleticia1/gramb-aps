import { useState } from 'react'
import { consulta } from '../api/http'
import { Aviso, Tabela, formatarCompetencia, formatarData, useDados, type Catalogo, type Vaga } from '../components/dados'

export function AgendasPage() {
  const [livres, setLivres] = useState(false)
  const { dados, erro } = useDados<Vaga[]>('/agendas?apenasLivres=' + livres)
  return <><h1>Agendas</h1><section>
    <label className="check"><input type="checkbox" checked={livres} onChange={e => setLivres(e.target.checked)} />Somente vagas livres</label>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Especialidade', 'Unidade', 'Horário', 'Situação']}
      linhas={dados?.map(x => [x.item, x.unidade, formatarData(x.horario), x.ocupada ? 'Ocupada' : 'Livre'])} />}
  </section></>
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
