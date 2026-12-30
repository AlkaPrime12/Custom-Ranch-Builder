using System;
namespace SlimeCorralSpawn
{
    internal static class BuilderLog
    {
        // Keep external exception text, paths, IDs and user names intact.
        static readonly string[][] labels=Array.ConvertAll(Rows.Split('\n'),s=>s.TrimEnd('\r').Split('|'));
        internal static string Text(string message){
            if(string.IsNullOrEmpty(message))return message;
            int lang=(int)Loc.Current;
            foreach(var row in labels){
                if(row.Length!=6)continue;
                message=message.Replace(row[0],row[lang],StringComparison.Ordinal);
                if(lang==0 && row[1]!=row[0])message=message.Replace(row[1],row[0],StringComparison.Ordinal);
            }
            return message;
        }
        const string Rows=@"[Inicio]|[Startup]|[启动]|[Запуск]|[Démarrage]|[Início]
[Carga]|[Loading]|[加载]|[Загрузка]|[Chargement]|[Carregamento]
[Recursos]|[Resources]|[资源]|[Ресурсы]|[Ressources]|[Recursos]
[Consumibles]|[Consumables]|[消耗品]|[Расходники]|[Consommables]|[Consumíveis]
[Parcelas]|[Plots]|[地块]|[Участки]|[Parcelles]|[Lotes]
CRB listo. Parches de juego pendientes.|CRB ready. Waiting for game patches.|CRB 已就绪，等待补丁。|CRB готов. Ожидание патчей.|CRB prêt. Correctifs en attente.|CRB pronto. Aguardando patches.
Parches CRB inicializados.|CRB patches initialized.|补丁已启动。|Патчи CRB готовы.|Correctifs CRB initialisés.|Patches CRB iniciados.
Protección de carga del Santuario instalada.|Conservatory loading guard installed.|温室加载保护已启用。|Защита загрузки оранжереи включена.|Protection de chargement de la serre activée.|Proteção de carregamento do Conservatório ativada.
Simulación lista. Activando los sistemas del mundo por etapas.|Simulation ready. Starting world systems in stages.|模拟已就绪，正在分阶段启动世界系统。|Симуляция готова. Запуск систем поэтапно.|Simulation prête. Démarrage progressif du monde.|Simulação pronta. Iniciando os sistemas em etapas.
Slot resuelto|Save identified|已找到存档|Найдено сохранение|Sauvegarde identifiée|Jogo salvo identificado
(archivo:|(file:|(文件:|(файл:|(fichier:|(arquivo:
Pisos/montañas listos en|Terrain ready in|地形加载用时|Ландшафт загружен за|Terrain chargé en|Terreno carregado em
Cola de modelos residentes al día en|Resident models ready in|常驻模型加载用时|Модели загружены за|Modèles chargés en|Modelos carregados em
registros en el slot|records in save|条存档记录|записей|enregistrements|registros no jogo
formas en el mapa base|shapes on the base map|个基础地图形状|фигур на карте|formes sur la carte|formas no mapa
 formas, | shapes, | 个形状, | фигур, | formes, | formas,
 marcadores| markers| 个标记| маркеров| marqueurs| marcadores
sin suelo cargado en el radio|no loaded ground in range|范围内无地面|нет загруженной поверхности|aucun sol chargé à proximité|sem chão carregado no raio
Modelo borrado|Model removed|已移除模型|Модель удалена|Modèle retiré|Modelo removido
generadores nativos disponibles|native generators available|个原生生成器|генераторов доступно|générateurs disponibles|geradores disponíveis
Sin ID de guardado, se pospone|No save ID, deferring|无存档编号，推迟|Нет ID сохранения, отложено|Aucun ID, report de|Sem ID, adiando
Índice cargado del manifiesto|Manifest index loaded|索引已加载|Индекс загружен|Index chargé|Índice carregado
modelos (instantáneo)|models (instant)|个模型|моделей|modèles|modelos
cargados |loaded |已加载 |загружено |chargés |carregados
spawner(s) de la partida|spawners from save|个生成器|генераторов|générateurs de la sauvegarde|geradores do jogo
Catálogo nativo retenido|Native catalog retained|已保留原生目录|Каталог сохранён|Catalogue conservé|Catálogo mantido
prefabs de cultivo|crop prefabs|个作物预制件|заготовок растений|modèles de culture|modelos de plantio
contenido restaurado en|restored contents of|已恢复|восстановлено|contenu restauré dans|conteúdo restaurado em
parcela(s) al volver|plots on return|块土地|участков|parcelles|lotes
sin catalog_index.scidx — el escaneo vivo + bake siguen funcionando.|catalog_index.scidx missing. Live scan and bake remain available.|未找到 catalog_index.scidx，仍可扫描。|Нет catalog_index.scidx. Сканирование доступно.|catalog_index.scidx absent. Analyse disponible.|Sem catalog_index.scidx. Varredura disponível.
catalogo del juego|game catalog|游戏目录|каталог игры|catalogue du jeu|catálogo do jogo
slimes base|base slimes|基础史莱姆|базовых слаймов|slimes de base|slimes básicos
largos aparte|separate largos|独立大型史莱姆|ларго отдельно|largos séparés|largos separados
 animales.| animals.| 动物。| животных.| animaux.| animais.
pendientes, por ejemplo|pending, including|等待中，例如|ожидают, например|en attente, dont|pendentes, incluindo
deshecho:|undone:|已撤销:|отменено:|annulé:|desfeito:
(quedan |(remaining |(剩余 |(осталось |(reste |(restam
Parcela eliminada:|Deleted plot:|地块已删除:|Участок удалён:|Parcelle supprimée:|Lote excluído:
Parches de colocación|Gadget placement patches|放置补丁|Патчи размещения|Correctifs de placement|Patches de colocação
omitidos/fallidos|skipped/failed|已跳过/失败|пропущено/ошибок|ignorés/échoués|ignorados/falharam";
    }
}
