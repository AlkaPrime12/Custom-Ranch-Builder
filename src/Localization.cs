using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn
{
    /// <summary>Localización del mod. Idiomas: ES, EN, ZH, RU, FR, PT. El índice del idioma se guarda en PlayerPrefs.</summary>
    public static class Loc
    {
        public enum Lang { ES, EN, ZH, RU, FR, PT }
        public static readonly string[] LangNames = { "Español", "English", "中文", "Русский", "Français", "Português" };

        private static Lang _cur = Lang.EN;   // default: English
        private static bool _loaded;

        public static Lang Current
        {
            get { EnsureLoaded(); return _cur; }
            set { _loaded = true; _cur = value; try { PlayerPrefs.SetInt("scs_lang", (int)value); PlayerPrefs.Save(); } catch { } }
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try { int i = PlayerPrefs.GetInt("scs_lang", 1); if (i >= 0 && i < 6) _cur = (Lang)i; } catch { }
        }

        private static Dictionary<string,string[]> native;
        internal static string Native(string es,string en)
        {
            int i=(int)Current;
            if(string.IsNullOrWhiteSpace(en))return es??"";
            if(i<2)return i==0 && !string.IsNullOrWhiteSpace(es)?es:en;
            if(native==null)
            {
                native=new(System.StringComparer.OrdinalIgnoreCase);
                foreach(var line in _t.Values)if(line.Length>=6 && !string.IsNullOrEmpty(line[1]))native.TryAdd(line[1],line);
                foreach(var row in Extra.Split('\n')){
                    var fields=row.Trim().Split('|');
                    if(fields.Length==5)native[fields[0]]=new[]{fields[0],fields[0],fields[1],fields[2],fields[3],fields[4]};
                }
                using var stream=typeof(Loc).Assembly.GetManifestResourceStream("CRB.Menu");
                if(stream!=null){
                    using var reader=new System.IO.StreamReader(stream);
                    while(reader.ReadLine() is string row){
                        var fields=row.Replace("\\n","\n").Split('\t');
                        if(fields.Length==5)native[fields[0]]=new[]{fields[0],fields[0],fields[1],fields[2],fields[3],fields[4]};
                    }
                }
            }
            string key=en.Trim();
            if(!native.TryGetValue(key,out var t) || string.IsNullOrWhiteSpace(t[i]))return en;
            int offset=en.Length-en.TrimStart().Length;
            return key.Length==en.Length?t[i]:en.Substring(0,offset)+t[i]+en.Substring(offset+key.Length);
        }
        private const string Extra=@"Build|建造|Стройка|Construire|Construir
Creatures|生物|Существа|Créatures|Criaturas
Browse and place models|浏览和放置模型|Выбор и размещение моделей|Choisir et placer un modèle|Escolher e colocar modelos
Scene|场景|Сцена|Scène|Cena
Plots|地块|Участки|Parcelles|Lotes
Prefabs|预制件|Шаблоны|Plans|Projetos
Parts|部件|Детали|Pièces|Peças
Free build|自由建造|Свободно|Libre|Livre
Settings|设置|Настройки|Réglages|Configurações
Maps|地图|Карты|Cartes|Mapas
Spawners|生成器|Генераторы|Générateurs|Geradores
My slimes|我的史莱姆|Мои слаймы|Mes slimes|Meus slimes
My designs|我的设计|Мои проекты|Mes créations|Meus designs
General|常规|Общие|Général|Geral
Appearance|外观|Облик|Apparence|Aparência
Gameplay|游戏|Игра|Jeu|Jogo
Files|文件|Файлы|Fichiers|Arquivos
Controls|控制|Управление|Commandes|Controles
Spawner markers|生成器标记|Метки генераторов|Repères de création|Marcadores
Snap points|吸附点|Привязка|Points d’accroche|Encaixes
Diagnostic log|诊断日志|Журнал|Journal|Diagnóstico
Local assets|本地资源|Локальные ресурсы|Cache local|Cache local
Distance loading|按距离加载|Загрузка по расстоянию|Chargement à distance|Carga por distância
Back|返回|Назад|Retour|Voltar
Find models|搜索模型|Поиск моделей|Chercher un modèle|Buscar modelos
Group|分组|Группа|Groupe|Grupo
More|更多|Ещё|Plus|Mais
Remove water|移除水|Убрать воду|Retirer l’eau|Remover água
Water|水|Вода|Eau|Água
Close|关闭|Закрыть|Fermer|Fechar
Building|建造|Строительство|Construction|Construção
On|开|Вкл|Oui|Sim
Off|关|Выкл|Non|Não
Zone|区域|Зона|Zone|Zona
Type|类型|Тип|Type|Tipo
Edit|编辑|Правка|Modifier|Editar
Models|模型|Модели|Modèles|Modelos
Show models|显示模型|Показать модели|Voir les modèles|Ver modelos
Search|搜索|Поиск|Recherche|Pesquisar
Browse catalog|浏览目录|Каталог|Catalogue|Catálogo
Browse all models|所有模型|Все модели|Tous les modèles|Todos os modelos
Recent|最近|Недавние|Récents|Recentes
Favorites|收藏|Избранное|Favoris|Favoritos
Water & lava|水与熔岩|Вода и лава|Eau et lave|Água e lava
Remove lava|移除熔岩|Убрать лаву|Retirer la lave|Remover lava
Look|视角|Обзор|Vue|Olhar
Duplicate|复制|Копия|Dupliquer|Duplicar
Delete pieces|删除部件|Удалить детали|Retirer des pièces|Remover peças
Undo|撤销|Отменить|Annuler|Desfazer
Redo|重做|Повторить|Rétablir|Refazer
Colour|颜色|Цвет|Couleur|Cor
Textures|纹理|Текстуры|Textures|Texturas
Local expansions|本地扩展|Дополнения|Extensions locales|Expansões locais
+ Capture area|+ 捕获区域|+ Снять зону|+ Capturer|+ Capturar
Installed|已安装|Установлено|Installés|Instalados
Mods folder|模组文件夹|Папка Mods|Dossier Mods|Pasta Mods
Refresh|刷新|Обновить|Actualiser|Atualizar
Open|打开|Открыть|Ouvrir|Abrir
Buy|购买|Купить|Acheter|Comprar
My plots|我的地块|Мои участки|Mes parcelles|Meus lotes
Size|大小|Размер|Taille|Tamanho
Price|价格|Цена|Prix|Preço
New slime|新史莱姆|Новый слайм|Nouveau slime|Novo slime
Plort design|定制结晶|Свой плорт|Créer un plorte|Criar plort
Plort name|结晶名称|Имя плорта|Nom du plorte|Nome do plort
Game plort|游戏结晶|Обычный плорт|Plorte du jeu|Plort do jogo
Custom plort|自定义结晶|Свой плорт|Plorte personnalisé|Plort personalizado
Return to editor|返回编辑器|В редактор|Retour à l’éditeur|Voltar ao editor
Summary|简介|Описание|Résumé|Resumo
Slimeology|史莱姆学|Слаймология|Slimologie|Slimologia
Rancher risks|牧场风险|Опасности|Risques|Riscos
Plortonomics|结晶经济学|Плортономика|Plortonomie|Plortonomia";
        public static void Cycle()
        {
            int n = ((int)Current + 1) % 6;
            Current = (Lang)n;
        }

        public static string T(string key)
        {
            EnsureLoaded();
            if (_t.TryGetValue(key, out var arr))
            {
                int i = (int)_cur;
                if (i >= 0 && i < arr.Length && !string.IsNullOrEmpty(arr[i])) return arr[i];
                return arr[0];
            }
            return key;
        }
        public static string T(string key, string fallback)
        {
            EnsureLoaded();
            if (_t.TryGetValue(key, out var arr))
            {
                int i = (int)_cur;
                if (i >= 0 && i < arr.Length && !string.IsNullOrEmpty(arr[i])) return arr[i];
                if (arr.Length > 0 && !string.IsNullOrEmpty(arr[0])) return arr[0];
            }
            return fallback;
        }
        public static string PlotName(Placement.PlotType type) => T("plot_" + type.ToString(), type.ToString());
        public static string StructName(string id) => T("struct_" + id, id);
        public static string CatName(UI.StructureCategory cat) => T("cat_" + cat.ToString());

        // ES, EN, ZH, RU, FR, PT
        private static readonly Dictionary<string, string[]> _t = new Dictionary<string, string[]>
        {
            { "tab_plots",   new[] { "PLOTS", "PLOTS", "地块", "УЧАСТКИ", "PARCELLES", "PARCELAS" } },
            { "tab_houses",  new[] { "PREFABS", "PREFABS", "预制件", "ЗАГОТОВКИ", "PRÉFABS", "PREFABS" } },
            { "tab_scene",   new[] { "ESCENA", "SCENE", "场景", "СЦЕНА", "SCÈNE", "CENA" } },
            { "tab_slimes", new[] { "SLIMES CUSTOM", "CUSTOM SLIMES", "自定义史莱姆", "СВОИ СЛАЙМЫ", "SLIMES PERSO", "SLIMES CUSTOM" } },
            { "slime_new", new[] { "Crear slime", "Create slime", "创建史莱姆", "Создать слайма", "Créer un slime", "Criar slime" } },
            { "tab_struct",  new[] { "ESTRUCT.", "STRUCT", "结构", "СТРОЕНИЯ", "STRUCT.", "ESTRUT." } },
            { "tab_free",    new[] { "LIBRE", "FREE BUILD", "自由建造", "СВОБОДНО", "LIBRE", "LIVRE" } },
            { "tab_config",  new[] { "CONFIG", "CONFIG", "设置", "НАСТРОЙКИ", "CONFIG", "CONFIG" } },
            { "tab_hub", new[] { "EXPANSIONES", "EXPANSIONS", "扩展", "РАСШИРЕНИЯ", "EXTENSIONS", "EXPANSÕES" } },
            { "cfg_creative_on", new[] { "Modo creativo: GRATIS (0 NB) — click para quitar", "Creative mode: FREE (0 NB) — click to turn off", "创造模式：免费 — 点击关闭", "Творческий режим: БЕСПЛАТНО — нажмите", "Mode creatif: GRATUIT — cliquez", "Modo criativo: GRATIS — clique" } },
            { "cfg_classic_ui", new[] { "Interfaz clásica (la de antes: borde rosa y botones con barra)", "Classic interface (the previous one: pink border and bar buttons)", "经典界面（之前那套：粉边和条形按钮）", "Классический интерфейс (прежний, с розовой полосой)", "Interface classique (l'ancienne : bordure rose)", "Interface clássica (a anterior: borda rosa)" } },
            { "buy_no_money", new[] { "No te alcanza: tenés {0} y cuesta {1} NB. En Config podés poner creativo (gratis).", "Not enough: you have {0}, it costs {1} NB. Config → Creative is free.", "余额不足：你有 {0}，需要 {1} NB。可在设置开启创造模式。", "Не хватает: у вас {0}, стоит {1} NB. В настройках — творческий режим.", "Pas assez : vous avez {0}, ça coûte {1} NB. Config → mode créatif.", "Não dá: você tem {0}, custa {1} NB. Em Config ative o criativo." } },
            { "upgrade_no_money", new[] { "Mejora bloqueada: tenés {0}, cuesta {1} NB.", "Upgrade blocked: you have {0}, it costs {1} NB.", "升级失败：你有 {0}，需要 {1} NB。", "Улучшение недоступно: у вас {0}, стоит {1}.", "Amélioration bloquée : {0} / {1} NB.", "Melhoria bloqueada: você tem {0}, custa {1} NB." } },
            { "cfg_hide_edit_hud", new[] { "Cartel [R] en el gadget más cercano (para moverlo; E lo muestra si está apagado)", "Show [R] prompt on the nearest gadget only (hold E to peek if off)", "仅在最近装置上显示 [R] 提示（关闭时按住 E 查看）", "Подсказка [R] только у ближайшего гаджета (удерживайте E, если выключено)", "Infobulle [R] uniquement sur le gadget le plus proche (maintenir E si desactive)", "Aviso [R] so no gadget mais proximo (segure E se estiver desligado)" } },
            { "cfg_wipe_assets", new[] { "Borrar assets descargados", "Delete downloaded assets", "删除已下载资源", "Удалить скачанные ассеты", "Effacer les assets telecharges", "Apagar assets baixados" } },
            { "cfg_wipe_assets_hint", new[] { "Borra modelos, texturas y miniaturas. «Guardar modelos cargados» reactiva la caché.", "Clears models, textures and thumbnails. Save loaded models to resume caching.", "清除模型、纹理和缩略图。保存已加载模型可恢复缓存。", "Удаляет модели, текстуры и миниатюры. Сохраните загруженные модели для возобновления.", "Efface modèles, textures et miniatures. Sauvez les modèles chargés pour réactiver le cache.", "Apaga modelos, texturas e miniaturas. Salve os modelos carregados para reativar o cache." } },
            { "cfg_wipe_assets_sure", new[] { "¿Borrar la caché? Clic otra vez", "Delete cache? Click again", "删除缓存？再点一次", "Удалить кэш? Ещё раз", "Effacer le cache ? Cliquez encore", "Apagar o cache? Clique de novo" } },
            { "cfg_wipe_assets_done", new[] { "Caché vaciada ({0} modelos). «Guardar modelos cargados» reactiva el guardado automático.", "Cache cleared ({0} models). Save loaded models to resume automatic caching.", "已清除缓存（{0} 个模型）。保存已加载模型可恢复缓存。", "Кэш очищен ({0}). Сохраните модели для возобновления.", "Cache vidé ({0}). Sauvez les modèles pour le réactiver.", "Cache limpo ({0}). Salve os modelos para reativá-lo." } },
            { "cfg_wipe_assets_failed", new[] { "No se pudo vaciar toda la caché.", "Could not clear the entire cache.", "未能完全清除缓存。", "Не удалось полностью очистить кэш.", "Le cache reste partiellement rempli.", "Falha ao limpar todo o cache." } },
            { "cfg_owned_assets", new[] { "Assets propios (anti arbol blanco)", "Owned assets (anti white tree)", "自有资源（防白树）", "Свои ассеты", "Assets propres", "Assets proprios" } },
            { "cfg_placed_stream", new[] { "Streaming de piezas lejanas", "Stream distant placed pieces", "远距离放置流式加载", "Стриминг дальних объектов", "Streaming pieces lointaines", "Streaming de pecas distantes" } },
            { "cfg_vanilla_prep", new[] { "Preparar save vanilla (quitar mod)", "Prepare vanilla save (remove mod)", "准备原版存档（移除模组）", "Подготовить ванильный сейв", "Preparer save vanilla", "Preparar save vanilla" } },
            { "cfg_vanilla_hint", new[] { "Desregistra parcelas custom del rancho vanilla. Lo de escena queda en la carpeta del mod.", "Unregisters custom plots from vanilla ranch. Scene pieces stay in the mod folder.", "从原版牧场注销自定义地块。场景件仍在模组文件夹。", "Снимает кастомные участки с ванильного ранчо.", "Deregistre les parcelles custom du ranch vanilla.", "Remove o registro das parcelas custom do rancho vanilla." } },
            { "cfg_vanilla_done", new[] { "Listo: {0} parcelas desregistradas. Guarda y podes sacar el mod.", "Done: {0} plots unregistered. Save, then you can remove the mod.", "完成：已注销 {0} 个地块。保存后可移除模组。", "Готово: {0} участков снято. Сохраните и можете убрать мод.", "OK: {0} parcelles deregistrees. Sauvegardez puis retirez le mod.", "Pronto: {0} parcelas removidas. Salve e pode tirar o mod." } },
            { "fb_legacy_banner", new[] { "Free Build es LEGADO (bloques). Para el mundo real usá la pestaña ESCENA.", "Free Build is LEGACY (blocks). For the real world use the SCENE tab.", "自由建造为旧版（方块）。真实世界请用场景页。", "Free Build — УСТАРЕВШЕЕ. Для мира используйте СЦЕНА.", "Free Build est LEGACY. Pour le monde reel: onglet SCENE.", "Free Build e LEGADO. Para o mundo real use a aba CENA." } },
            { "fb_legacy_detail", new[] {
                "Estas herramientas dibujan bloques/trazos planos. No son el terreno del juego. Las rocas, acantilados, vallas y suelos reales están en ESCENA. Las herramientas de abajo quedan ocultas hasta que las actives.",
                "These tools draw flat blocks/strokes. They are not the game world. Real rocks, cliffs, fences and floors are in SCENE. The tools below stay hidden until you unlock them.",
                "这些工具绘制平面方块/笔触，不是游戏世界。真实岩石、悬崖、围栏和地面在「场景」。下方工具默认隐藏，需手动解锁。",
                "Эти инструменты рисуют плоские блоки. Это не мир игры. Скалы, утёсы, заборы и полы — во вкладке СЦЕНА. Инструменты ниже скрыты, пока не разблокируете.",
                "Ces outils dessinent des blocs plats. Ce n'est pas le monde du jeu. Rochers, falaises, barrieres et sols sont dans SCENE. Les outils ci-dessous restent caches tant que vous ne les activez pas.",
                "Essas ferramentas desenham blocos planos. Nao sao o mundo do jogo. Rochas, penhascos, cercas e pisos reais estao em CENA. As ferramentas abaixo ficam ocultas ate voce ativar." } },
            { "fb_unlock", new[] { "Mostrar herramientas legado (bajo tu riesgo)", "Show legacy tools (at your own risk)", "显示旧版工具（自行承担）", "Показать устаревшие инструменты", "Afficher les outils legacy (a vos risques)", "Mostrar ferramentas legado (por sua conta)" } },
            { "cfg_show_tut", new[] { "Ver tutorial de inicio", "Show starter tutorial", "查看入门教程", "Показать обучалку", "Afficher le tutoriel de demarrage", "Ver tutorial inicial" } },
            { "garden_unlock_need", new[] {
                "Para desbloquear jardines custom: desocultá las parcelas del juego o acercate a un jardín vanilla, y colocá un jardín custom. Se copia la tabla de semillas UNA vez y queda guardada para siempre.",
                "To unlock custom gardens: unhide vanilla plots or stand by a vanilla garden, then place a custom garden. The seed table is copied once and saved forever.",
                "解锁自定义花园：取消隐藏原版地块或靠近原版花园，再放置一个自定义花园。种子表只复制一次并永久保存。",
                "Чтобы открыть свои сады: покажите ванильные участки или встаньте у ванильного сада и поставьте свой. Таблица семян копируется один раз и сохраняется навсегда.",
                "Pour debloquer les jardins custom : reaffichez les parcelles vanilla ou approchez un jardin vanilla, puis placez un jardin custom. La table de graines se copie une fois pour toujours.",
                "Para desbloquear jardins custom: mostre as parcelas vanilla ou chegue perto de um jardim vanilla e coloque um jardim custom. A tabela de sementes copia uma vez e fica para sempre." } },
            { "garden_unlock_ok", new[] {
                "Jardines custom desbloqueados. La tabla de semillas quedó guardada para siempre (no hace falta el jardín vanilla).",
                "Custom gardens unlocked. The seed table is saved forever (no vanilla garden needed after this).",
                "自定义花园已解锁。种子表已永久保存（之后不再需要原版花园）。",
                "Свои сады открыты. Таблица семян сохранена навсегда (ванильный сад больше не нужен).",
                "Jardins custom debloques. La table de graines est enregistree pour toujours (plus besoin du jardin vanilla).",
                "Jardins custom desbloqueados. A tabela de sementes ficou salva para sempre (nao precisa mais do jardim vanilla)." } },
            { "section_cap_btn", new[] { "Capturar seccion", "Capture section", "捕获区域", "Захватить секцию", "Capturer section", "Capturar secao" } },
            { "section_place_btn", new[] { "Pegar seccion", "Stamp section", "粘贴区域", "Вставить секцию", "Coller section", "Colar secao" } },
            { "section_cap_title", new[] { "SECCION — capturar", "SECTION — capture", "区域 — 捕获", "СЕКЦИЯ — захват", "SECTION — capture", "SECAO — capturar" } },
            { "section_place_title", new[] { "SECCION — pegar", "SECTION — stamp", "区域 — 粘贴", "СЕКЦИЯ — вставка", "SECTION — coller", "SECAO — colar" } },
            { "section_step1", new[] { "Click 1ra esquina", "Click 1st corner", "点击第一角", "Клик 1-й угол", "Clic 1er coin", "Clique 1o canto" } },
            { "section_step2", new[] { "Click 2da esquina, ENTER confirma", "Click 2nd corner, ENTER confirms", "点击第二角，回车确认", "Клик 2-й угол, ENTER", "Clic 2e coin, ENTREE", "Clique 2o canto, ENTER" } },
            { "section_place_hint", new[] { "Apunta y click izquierdo para pegar", "Aim and left-click to stamp", "瞄准并左键粘贴", "Наведи и ЛКМ", "Visez et clic gauche", "Mire e clique esquerdo" } },
            { "section_captured", new[] { "Seccion guardada: {0} piezas", "Section saved: {0} pieces", "已保存区域：{0} 件", "Секция сохранена: {0}", "Section enregistree: {0}", "Secao salva: {0} pecas" } },
            { "section_placed", new[] { "Seccion pegada: {0} piezas", "Section stamped: {0} pieces", "已粘贴：{0} 件", "Секция вставлена: {0}", "Section colle: {0}", "Secao colada: {0}" } },
            { "section_empty", new[] { "No hay seccion capturada", "No section captured yet", "尚未捕获区域", "Нет захваченной секции", "Aucune section capturee", "Nenhuma secao capturada" } },
            { "prop_charm", new[] { "Amuleto", "Charm", "护符", "Амулет", "Charme", "Amuleto" } },
            { "prop_barrier_ok", new[] { "Barrera funcional", "Functional barrier", "功能屏障", "Рабочий барьер", "Barriere fonctionnelle", "Barreira funcional" } },
            { "prop_barrier_visual", new[] { "Barrera (visual)", "Barrier (visual only)", "屏障（仅视觉）", "Барьер (вид)", "Barriere (visuelle)", "Barreira (visual)" } },
            { "hint_f5_once", new[] { "Custom Ranch Builder: F5 o Start (mando) abre el menu", "Custom Ranch Builder: F5 or Start (gamepad) opens the menu", "Custom Ranch Builder：F5 或 Start 打开菜单", "Custom Ranch Builder: F5 или Start", "Custom Ranch Builder: F5 ou Start", "Custom Ranch Builder: F5 ou Start abre o menu" } },
            { "credits_aidanamite", new[] { "Inspirado en Custom Construction de Aidanamite", "Inspired by Aidanamite's Custom Construction", "灵感来自 Aidanamite 的 Custom Construction", "Вдохновлено Custom Construction (Aidanamite)", "Inspire de Custom Construction d'Aidanamite", "Inspirado em Custom Construction de Aidanamite" } },

            { "cfg_title",   new[] { "CONFIGURACIÓN DEL MOD", "MOD SETTINGS", "模组设置", "НАСТРОЙКИ МОДА", "RÉGLAGES DU MOD", "CONFIGURAÇÃO DO MOD" } },
            { "cfg_lang",    new[] { "Idioma", "Language", "语言", "Язык", "Langue", "Idioma" } },
            { "cfg_lang_hint", new[] { "Click para cambiar el idioma del mod.", "Click to change the mod language.", "点击切换模组语言。", "Нажмите, чтобы сменить язык мода.", "Cliquez pour changer la langue du mod.", "Clique para mudar o idioma do mod." } },
            { "cfg_dark_mode", new[] { "Modo oscuro", "Dark mode", "深色模式", "Тёмный режим", "Mode sombre", "Modo escuro" } },
            // Free Build: subtítulos de las tarjetas de herramientas + botón de borrar lo dibujado
            { "mat_picker_title", new[] { "MATERIAL", "MATERIAL", "材质", "МАТЕРИАЛ", "MATÉRIAU", "MATERIAL" } },
            { "cfg_ui_scale_tip", new[] { "Tamaño del menú: agranda o achica el panel y las letras.",
                                          "Menu size: makes the panel and text bigger or smaller.",
                                          "菜单大小：放大或缩小面板与文字。",
                                          "Размер меню: увеличить или уменьшить панель и текст.",
                                          "Taille du menu : agrandit ou réduit le panneau et le texte.", "Tamanho do menu: aumenta ou diminui o painel e as letras." } },
            { "fb_sub_floor",  new[] { "2 esquinas → rellena", "2 corners → fill", "两角 → 填充", "2 угла → заливка", "2 coins → remplir", "2 cantos → preenche" } },
            { "fb_sub_draw",   new[] { "Pincel a mano alzada", "Freehand brush", "手绘笔刷", "Кисть от руки", "Pinceau à main levée", "Pincel à mão livre" } },
            { "fb_sub_shape",  new[] { "Puntos → forma libre", "Points → free shape", "点 → 自由形状", "Точки → форма", "Points → forme libre", "Pontos → forma livre" } },
            { "fb_sub_remove", new[] { "Apuntá y click (F9)", "Aim and click (F9)", "瞄准点击 (F9)", "Наведи и жми (F9)", "Visez et cliquez (F9)", "Mire e clique (F9)" } },
            { "fb_erase_drawn",new[] { "Borrar lo dibujado", "Erase drawn pieces", "清除已绘制", "Удалить нарисованное", "Effacer le dessin", "Apagar o que foi desenhado" } },
            { "fb_erase_sub",  new[] { "Suelos y formas a mano", "Hand-drawn floors/shapes", "手绘地板与形状", "Полы и формы от руки", "Sols et formes dessinés", "Pisos e formas à mão" } },
            { "fb_erase_tip",  new[] { "Borra TODO lo dibujado a mano (no toca las estructuras del catálogo).",
                                       "Erases ALL hand-drawn pieces (catalog structures are untouched).",
                                       "清除所有手绘部件（不影响目录结构）。",
                                       "Удаляет всё нарисованное вручную (каталожные постройки не трогает).",
                                       "Efface tout le dessin à la main (les structures du catalogue restent).", "Apaga TUDO que foi desenhado à mão (não mexe nas estruturas do catálogo)." } },
            { "fb_erase_confirm", new[] { "¿Seguro? Click de nuevo para BORRAR.", "Sure? Click again to ERASE.",
                                          "确定吗？再次点击以清除。", "Уверены? Нажмите ещё раз, чтобы УДАЛИТЬ.",
                                          "Sûr ? Cliquez à nouveau pour EFFACER.", "Tem certeza? Clique de novo para APAGAR." } },
            { "cfg_options", new[] { "OPCIONES", "OPTIONS", "选项", "ОПЦИИ", "OPTIONS", "OPÇÕES" } },
            { "cfg_perf", new[] { "Rendimiento", "Performance", "性能", "Производительность", "Performances", "Desempenho" } },
            { "cfg_hide_plots", new[] { "Ocultar parcelas del juego", "Hide the game's plots", "隐藏原有地块", "Скрыть участки игры", "Masquer les parcelles du jeu", "Esconder parcelas do jogo" } },
            { "cfg_pad", new[] { "Mando", "Controller", "手柄", "Геймпад", "Manette", "Controle" } },
            { "tab_music", new[] { "Musica", "Music", "音乐", "Музыка", "Musique", "Música" } },
            { "mus_page_zones", new[] { "Zonas", "Zones", "区域", "Зоны", "Zones", "Zonas" } },
            { "mus_apply_now", new[] { "Aplicar ahora", "Apply now", "立即应用", "Применить", "Appliquer", "Aplicar agora" } },
            { "mus_show_bounds", new[] { "Ver limites de zona", "Show zone bounds", "显示区域边界", "Границы зон", "Limites de zone", "Ver limites da zona" } },
            { "mus_pick_track", new[] { "Elegir cancion", "Pick a track", "选择音乐", "Выбрать трек", "Choisir un morceau", "Escolher música" } },
            { "mus_slot_all", new[] { "Siempre", "All day", "全天", "Всегда", "Toujours", "Sempre" } },
            { "mus_open_folder", new[] { "Abrir carpeta", "Open folder", "打开文件夹", "Открыть папку", "Ouvrir le dossier", "Abrir pasta" } },
            { "mus_pick_hint", new[] { "Toca ▶ para escucharla; toca el nombre para ponerla en la franja elegida.", "Hit ▶ to hear it; hit the name to set it for the chosen time slot.", "点 ▶ 试听，点名称应用到所选时段。", "▶ — прослушать; название — назначить.", "▶ pour écouter ; le nom pour l'assigner.", "Toque ▶ para ouvir; toque no nome para usá-la na faixa de horário escolhida." } },
            { "mus_listen_hint", new[] { "Toca una para escucharla ahora mismo.", "Tap one to hear it right now.", "点击即可试听。", "Нажмите, чтобы послушать.", "Touchez pour écouter.", "Toque em uma para ouvir agora mesmo." } },
            { "mus_page_tracks", new[] { "Pistas del juego", "Game tracks", "游戏音轨", "Треки игры", "Pistes du jeu", "Faixas do jogo" } },
            { "mus_page_custom", new[] { "Mi musica", "My music", "我的音乐", "Моя музыка", "Ma musique", "Minha música" } },
            { "mus_scan_tracks", new[] { "Buscar las pistas del juego", "Scan the game's tracks", "扫描游戏音轨", "Найти треки", "Analyser les pistes", "Procurar as faixas do jogo" } },
            { "mus_refresh", new[] { "Releer la carpeta", "Rescan the folder", "重新扫描文件夹", "Обновить", "Relire le dossier", "Reler a pasta" } },
            { "mus_stop", new[] { "Parar", "Stop", "停止", "Стоп", "Arrêter", "Parar" } },
            { "mus_volume", new[] { "Volumen", "Volume", "音量", "Громкость", "Volume", "Volume" } },
            { "mus_custom_hint", new[] { "Deja tus archivos .mp3, .ogg o .wav en esta carpeta y apareceran aca.", "Drop your .mp3, .ogg or .wav files in this folder and they show up here.", "将 .mp3、.ogg 或 .wav 文件放入此文件夹即可显示。", "Положите файлы .mp3, .ogg или .wav в эту папку.", "Déposez vos fichiers .mp3, .ogg ou .wav dans ce dossier.", "Coloque seus arquivos .mp3, .ogg ou .wav nesta pasta e eles aparecem aqui." } },
            { "mus_custom_empty", new[] { "No hay archivos todavia. Copia musica a la carpeta y toca Releer.", "No files yet. Copy music into the folder and hit Rescan.", "还没有文件。复制音乐后点重新扫描。", "Файлов пока нет. Скопируйте музыку.", "Aucun fichier. Copiez de la musique puis relisez.", "Ainda não há arquivos. Copie músicas para a pasta e toque em Reler." } },
            { "mus_title", new[] { "Musica por zona", "Zone music", "分区音乐", "Музыка по зонам", "Musique par zone", "Música por zona" } },
            { "mus_scan", new[] { "Buscar zonas del juego", "Scan the game's zones", "扫描游戏区域", "Найти зоны", "Analyser les zones", "Procurar zonas do jogo" } },
            { "mus_scan_hint", new[] { "Lee las zonas y que musica tiene cada una. No reproduce ni descarga nada.", "Reads the zones and what music each one has. Nothing is played or downloaded.", "读取区域及其音乐。不会播放或下载。", "Читает зоны и их музыку. Ничего не играет.", "Lit les zones et leur musique. Rien n'est joué ni téléchargé.", "Lê as zonas e a música de cada uma. Não reproduz nem baixa nada." } },
            { "mus_morning", new[] { "Manana", "Morning", "早晨", "Утро", "Matin", "Manhã" } },
            { "mus_afternoon", new[] { "Tarde", "Afternoon", "下午", "День", "Après-midi", "Tarde" } },
            { "mus_night", new[] { "Noche", "Night", "夜晚", "Ночь", "Nuit", "Noite" } },
            { "mus_first", new[] { "Primera visita", "First visit", "首次到访", "Первый визит", "Première visite", "Primeira visita" } },
            { "mus_change", new[] { "Cambiar la musica", "Change the music", "更换音乐", "Сменить музыку", "Changer la musique", "Trocar a música" } },
            { "mus_revert", new[] { "Volver a la original", "Back to the original", "恢复原音乐", "Вернуть оригинал", "Revenir à l'originale", "Voltar à original" } },
            { "mus_pick_for", new[] { "Elegi de que zona tomar la musica para", "Pick which zone's music to use for", "选择使用哪个区域的音乐：", "Выберите музыку для", "Choisissez la musique pour", "Escolha de qual zona pegar a música para" } },
            { "mus_back", new[] { "Volver", "Back", "返回", "Назад", "Retour", "Voltar" } },
            { "mus_using", new[] { "Suena con la musica de", "Playing the music of", "正在使用音乐：", "Играет музыка", "Joue la musique de", "Toca com a música de" } },
            { "mus_changed", new[] { "zona(s) con la musica cambiada", "zone(s) with changed music", "个区域已更改音乐", "зон с изменённой музыкой", "zone(s) modifiée(s)", "zona(s) com a música trocada" } },
            { "cfg_pad_ok", new[] { "Conectado", "Connected", "已连接", "Подключен", "Connectée", "Conectado" } },
            { "cfg_pad_none", new[] { "Sin mando conectado", "No controller connected", "未连接手柄", "Геймпад не подключен", "Aucune manette", "Nenhum controle conectado" } },
            { "cfg_pad_help", new[] { "Start abre el menu · stick izq mueve el puntero · A confirma · B cancela · LB/RB giran · stick der escala", "Start opens the menu · left stick moves the pointer · A confirms · B cancels · LB/RB rotate · right stick scales", "Start 打开菜单 · 左摇杆移动指针 · A 确认 · B 取消 · LB/RB 旋转 · 右摇杆缩放", "Start — меню · левый стик — курсор · A — ок · B — отмена · LB/RB — поворот", "Start ouvre le menu · stick gauche déplace le pointeur · A confirme · B annule · LB/RB tournent", "Start abre o menu · analógico esq. move o cursor · A confirma · B cancela · LB/RB giram · analógico dir. escala" } },
            { "cfg_hide_plots_hint", new[] { "Las esconde para poder construir a gusto. NO las borra: siguen existiendo y guardandose.", "Hides them so you can build freely. Does NOT delete them: they still exist and still save.", "隐藏它们以便自由建造。不会删除：它们仍然存在并保存。", "Скрывает их для свободной стройки. НЕ удаляет: они сохраняются.", "Les masque pour construire librement. Ne les supprime PAS : elles existent toujours.", "Esconde as parcelas para você construir à vontade. NÃO as apaga: continuam existindo e sendo salvas." } },
            { "cfg_perf_hint", new[] { "Cuanto trabaja el mod por frame al cargar. Bajalo si te caen los FPS o si tu equipo tiene poca memoria.", "How much work the mod does per frame while loading. Lower it if your FPS drop or your device has little memory.", "加载时每帧的工作量。如果帧率下降或内存不足，请调低。", "Сколько мод работает за кадр при загрузке. Снизьте, если падает FPS.", "Charge de travail par image. Baissez-la si vos FPS chutent ou si votre appareil a peu de memoire.", "Quanto o mod trabalha por quadro ao carregar. Diminua se o FPS cair ou se seu PC tiver pouca memória." } },
            { "perf_low", new[] { "Equipo modesto", "Low-end device", "低配设备", "Слабое устройство", "Appareil modeste", "PC modesto" } },
            { "perf_balanced", new[] { "Equilibrado", "Balanced", "平衡", "Сбалансированно", "Équilibré", "Equilibrado" } },
            { "perf_fast", new[] { "Carga instantanea", "Instant loading", "即时加载", "Мгновенная загрузка", "Chargement instantané", "Carga instantânea" } },
            { "cfg_cost_test", new[] { "Costo de construcción: 1 NB (test) — click para alternar", "Build cost: 1 NB (test) — click to toggle", "建造费用：1 NB（测试）— 点击切换", "Цена постройки: 1 NB (тест) — нажмите", "Coût: 1 NB (test) — cliquez", "Custo de construção: 1 NB (teste) — clique para alternar" } },
            { "cfg_cost_real", new[] { "Costo de construcción: real — click para alternar", "Build cost: real — click to toggle", "建造费用：真实 — 点击切换", "Цена постройки: реальная — нажмите", "Coût: réel — cliquez", "Custo de construção: real — clique para alternar" } },
            { "cfg_keys",    new[] {
                "Teclas configurables en KEYBINDS abajo.\nEn construcción mod: ↑/↓ altura, [ ] escala, G grilla.\nGadgets vanilla: activá Colocación custom en Config.",
                "Keys are configurable under KEYBINDS below.\nMod build: ↑/↓ height, [ ] scale, G grid.\nVanilla gadgets: enable Custom placement in Config.",
                "按键可在下方 KEYBINDS 中配置。\n模组建造：↑/↓ 高度，[ ] 缩放，G 网格。\n原版小工具：在配置中启用自定义放置。",
                "Клавиши настраиваются в KEYBINDS ниже.\nСтройка мода: ↑/↓ высота, [ ] масштаб, G сетка.\nГаджеты игры: включите размещение в настройках.",
                "Touches configurables sous KEYBINDS ci-dessous.\nConstruction mod: ↑/↓ hauteur, [ ] échelle, G grille.\nGadgets vanilla: activez le placement custom dans Config.", "Teclas configuráveis em TECLAS abaixo.\nNa construção do mod: ↑/↓ altura, [ ] escala, G grade.\nGadgets do jogo: ative Colocação custom em Config." } },

            { "cfg_gadget_on", new[] {
                "Colocación custom de gadgets: ACTIVADA (click para desactivar)",
                "Custom gadget placement: ON (click to disable)",
                "自定义小工具放置：开启（点击关闭）",
                "Свободное размещение гаджетов: ВКЛ (нажмите чтобы выкл.)",
                "Placement custom gadgets: ACTIVÉ (cliquez pour désactiver)", "Colocação custom de gadgets: ATIVADA (clique para desativar)" } },
            { "cfg_gadget_off", new[] {
                "Colocación custom de gadgets: desactivada (click para activar)",
                "Custom gadget placement: OFF (click to enable)",
                "自定义小工具放置：关闭（点击开启）",
                "Свободное размещение гаджетов: ВЫКЛ (нажмите чтобы вкл.)",
                "Placement custom gadgets: DÉSACTIVÉ (cliquez pour activer)", "Colocação custom de gadgets: desativada (clique para ativar)" } },
            { "cfg_gadget_hint", new[] {
                "Permite colocar gadgets del juego en cualquier sitio, en el aire, tocando plots. ↑/↓ sube/baja.",
                "Place game gadgets anywhere, in the air, on plots. ↑/↓ raises/lowers.",
                "允许在任何位置放置游戏小工具，包括空中和地块上。↑/↓ 升降。",
                "Размещайте гаджеты где угодно, в воздухе, на участках. ↑/↓ вверх/вниз.",
                "Placez les gadgets partout, en l'air, sur les parcelles. ↑/↓ monte/descend.", "Permite colocar gadgets do jogo em qualquer lugar, no ar, encostando em parcelas. ↑/↓ sobe/desce." } },
            { "cfg_keybinds_btn", new[] { "TECLAS", "KEYBINDS", "按键绑定", "КЛАВИШИ", "TOUCHES", "TECLAS" } },
            { "cfg_keybinds_title", new[] { "TECLAS DEL MOD", "MOD KEYBINDS", "模组按键", "КЛАВИШИ МОДА", "TOUCHES DU MOD", "TECLAS DO MOD" } },
            { "cfg_keybind_press", new[] { "Pulsá una tecla… (Esc = cancelar)", "Press a key… (Esc = cancel)", "请按键…（Esc 取消）", "Нажмите клавишу… (Esc = отмена)", "Appuyez sur une touche… (Esc = annuler)", "Pressione uma tecla… (Esc = cancelar)" } },
            { "cfg_keybind_reset", new[] { "Restaurar predeterminados", "Reset to defaults", "恢复默认", "Сбросить", "Réinitialiser", "Restaurar padrões" } },
            { "cfg_back", new[] { "◄ Volver", "◄ Back", "◄ 返回", "◄ Назад", "◄ Retour", "◄ Voltar" } },
            { "key_open_menu", new[] { "Abrir menú del mod", "Open mod menu", "打开模组菜单", "Меню мода", "Menu du mod", "Abrir menu do mod" } },
            { "key_paint", new[] { "Herramienta de pintura", "Paint tool", "画笔工具", "Кисть", "Outil peinture", "Ferramenta de pintura" } },
            { "key_remove", new[] { "Herramienta de borrar", "Remove tool", "删除工具", "Удаление", "Outil suppression", "Ferramenta de apagar" } },
            { "key_confirm_edit", new[] { "Confirmar edición de gadget", "Confirm gadget edit", "确认小工具编辑", "Подтвердить редактирование", "Confirmer édition gadget", "Confirmar edição do gadget" } },
            { "key_delete_scene", new[] { "Borrar modelo de escena", "Delete scene model", "删除场景模型", "Удалить модель сцены", "Supprimer modèle de scène", "Apagar modelo de cena" } },
            { "gadget_height_hud", new[] {
                "Gadget ↑/↓ altura ({0}m) · RePág/AvPág fino · Inicio reset",
                "Gadget ↑/↓ height ({0}m) · PgUp/PgDn fine · Home reset",
                "小工具 ↑/↓ 高度 ({0}m)",
                "Гаджет ↑/↓ высота ({0}m)",
                "Gadget ↑/↓ hauteur ({0}m)", "Gadget ↑/↓ altura ({0}m) · PgUp/PgDn fino · Home reset" } },
            { "gadget_modes", new[] { "mover / girar / libre", "move / rotate / free", "移动 / 旋转 / 自由", "двигать / вращать / свободно", "déplacer / tourner / libre", "mover / girar / livre" } },
            { "gadget_freecam_key", new[] { "camara libre", "free cam", "自由镜头", "своб. камера", "caméra libre", "câmera livre" } },
            { "gadget_edit", new[] {
                "Mover / Editar",
                "Move / Edit",
                "移动 / 编辑",
                "Переместить / Редактировать",
                "Déplacer / Modifier", "Mover / Editar" } },

            { "cfg_save_title", new[] { "GUARDADO DEL MOD", "MOD SAVE / BACKUP", "模组存档", "СОХРАНЕНИЕ МОДА", "SAUVEGARDE DU MOD", "SAVES DO MOD" } },
            { "cfg_backup_now", new[] { "Crear copia de seguridad ahora", "Create backup now", "立即创建备份", "Создать резервную копию", "Créer une sauvegarde", "Criar cópia de segurança agora" } },
            { "cfg_export", new[] { "Exportar build completo", "Export full build", "导出完整建造", "Экспорт всей постройки", "Exporter la construction", "Exportar build completo" } },
            { "cfg_import_merge", new[] { "Importar y fusionar", "Import and merge", "导入并合并", "Импорт и слияние", "Importer et fusionner", "Importar e mesclar" } },
            { "cfg_import_replace", new[] { "Importar y reemplazar todo", "Import and replace all", "导入并全部替换", "Импорт с заменой", "Importer et tout remplacer", "Importar e substituir tudo" } },
            { "cfg_restore", new[] { "Restaurar copia seleccionada", "Restore selected backup", "恢复所选备份", "Восстановить выбранную копию", "Restaurer la sauvegarde", "Restaurar cópia selecionada" } },
            { "cfg_open_folder", new[] { "Abrir carpeta de saves", "Open saves folder", "打开存档文件夹", "Открыть папку сохранений", "Ouvrir le dossier des sauvegardes", "Abrir pasta de saves" } },
            { "cfg_selected_save", new[] { "Save seleccionado:", "Selected save:", "所选存档：", "Выбранное сохранение:", "Sauvegarde sélectionnée :", "Save selecionado:" } },
            { "cfg_kind_backup", new[] { "Copia automática", "Auto backup", "自动备份", "Автокопия", "Sauvegarde auto", "Cópia automática" } },
            { "cfg_kind_import", new[] { "Exportar / importar", "Export / import", "导出/导入", "Экспорт / импорт", "Exporter / importer", "Exportar / importar" } },
            { "cfg_rename", new[] { "Renombrar save", "Rename save", "重命名存档", "Переименовать", "Renommer", "Renomear save" } },
            { "cfg_rename_hint", new[] { "Nuevo nombre:", "New name:", "新名称：", "Новое имя:", "Nouveau nom :", "Novo nome:" } },
            { "cfg_rename_ok", new[] { "Guardar nombre", "Save name", "保存名称", "Сохранить", "Enregistrer", "Salvar nome" } },
            { "cfg_rename_done", new[] { "Nombre actualizado.", "Name updated.", "名称已更新。", "Имя обновлено.", "Nom mis à jour.", "Nome atualizado." } },
            { "cfg_no_saves", new[] { "No hay saves todavía. Exportá o creá una copia.", "No saves yet. Export or create a backup.", "尚无存档。", "Нет сохранений.", "Aucune sauvegarde.", "Ainda não há saves. Exporte ou crie uma cópia." } },
            { "cfg_pack_hint", new[] {
                "Los saves (.scs-pack.json) están en:\nDocuments/SlimeRancher2/SlimeCorralSpawn/imports/\nPodés copiar archivos ahí para importar builds viejos o de otras personas.\nTras importar, recarga el rancho (salir y volver a entrar).",
                "Save files (.scs-pack.json) are in:\nDocuments/SlimeRancher2/SlimeCorralSpawn/imports/\nCopy files there to import old or shared builds.\nAfter import, reload the ranch (leave and re-enter).",
                "存档位于:\nDocuments/SlimeRancher2/SlimeCorralSpawn/imports/\n导入后请重新进入牧场。",
                "Файлы в:\nDocuments/SlimeRancher2/SlimeCorralSpawn/imports/\nПосле импорта перезайдите в ранчо.",
                "Fichiers dans:\nDocuments/SlimeRancher2/SlimeCorralSpawn/imports/\nAprès import, rechargez le ranch.", "Os saves (.scs-pack.json) ficam em:\nDocuments/SlimeRancher2/SlimeCorralSpawn/imports/\nVocê pode copiar arquivos aí para importar builds antigos ou de outras pessoas.\nDepois de importar, recarregue o rancho (sair e entrar de novo)." } },
            { "cfg_pack_ok", new[] { "Listo: ", "Done: ", "完成：", "Готово: ", "OK : ", "Pronto: " } },
            { "cfg_pack_fail", new[] { "Error al guardar/importar.", "Save/import failed.", "保存/导入失败。", "Ошибка сохранения/импорта.", "Échec sauvegarde/import.", "Erro ao salvar/importar." } },
            { "cfg_reload_hint", new[] { "Recarga el rancho para ver los cambios.", "Reload the ranch to see changes.", "重新进入牧场以查看更改。", "Перезайдите в ранчо.", "Rechargez le ranch.", "Recarregue o rancho para ver as mudanças." } },
            { "cfg_clear_title", new[] { "⚠  Borrar todo", "⚠  Clear All", "⚠  全部清除", "⚠  Очистить всё", "⚠  Tout effacer", "⚠  Apagar tudo" } },
            { "cfg_clear_btn", new[] { "BORRAR TODO", "CLEAR ALL", "全部清除", "ОЧИСТИТЬ ВСЁ", "TOUT EFFACER", "APAGAR TUDO" } },
            { "cfg_clear_hint", new[] {
                "Borra TODO lo custom: corrales, paredes, pisos, techos y pintura. No se puede deshacer.",
                "Deletes ALL custom content: corrals, walls, floors, roofs and paint. This cannot be undone.",
                "删除全部自定义内容：围栏、墙壁、地板、屋顶和涂装。无法撤销。",
                "Удаляет ВСЁ своё: загоны, стены, полы, крыши и краску. Отменить нельзя.",
                "Efface TOUT le contenu custom : enclos, murs, sols, toits et peinture. Irréversible.",
                "Apaga TUDO o custom: currais, paredes, pisos, telhados e pintura. Não dá para desfazer." } },
            { "cfg_clear_sure", new[] { "¿Seguro?", "Are you sure?", "确定吗？", "Точно?", "Vous êtes sûr ?", "Tem certeza?" } },
            { "cfg_clear_really", new[] { "¿REALMENTE seguro?", "Are you REALLY sure?", "真的确定吗？", "ВЫ ТОЧНО УВЕРЕНЫ?", "Vraiment sûr ?", "TEM CERTEZA MESMO?" } },
            { "cfg_clear_yes", new[] { "Sí", "Yes", "是", "Да", "Oui", "Sim" } },
            { "cfg_clear_yes_all", new[] { "SÍ, BORRAR TODO", "YES, DELETE ALL", "是，全部删除", "ДА, УДАЛИТЬ ВСЁ", "OUI, TOUT EFFACER", "SIM, APAGAR TUDO" } },
            { "cfg_clear_done", new[] { "Borrado: {0} parcelas + estructuras + pintura.", "Deleted: {0} plots + structures + paint.", "已删除：{0} 地块 + 结构 + 涂装。", "Удалено: {0} участков + построек + краски.", "Effacé : {0} parcelles + structures + peinture.", "Apagado: {0} parcelas + estruturas + pintura." } },
            { "mus_current_zone", new[] { "Zona actual: {0}", "Current zone: {0}", "当前区域：{0}", "Текущая зона: {0}", "Zone actuelle : {0}", "Zona atual: {0}" } },

            { "paint_paint",   new[] { "PINTAR", "PAINT", "上色", "ЦВЕТ", "PEINDRE", "PINTAR" } },
            { "paint_texture", new[] { "TEXTURA", "TEXTURE", "材质", "ТЕКСТУРА", "TEXTURE", "TEXTURA" } },
            { "paint_hint",    new[] {
                "Click IZQ = Aplicar    R = Pintar/Textura    E = Color    Q = Material    F7/Esc = Salir",
                "L-Click = Apply    R = Paint/Texture    E = Color    Q = Material    F7/Esc = Exit",
                "左键 = 应用    R = 上色/材质    E = 颜色    Q = 材质    F7/Esc = 退出",
                "ЛКМ = Применить    R = Цвет/Текстура    E = Цвет    Q = Материал    F7/Esc = Выход",
                "Clic G = Appliquer    R = Peindre/Texture    E = Couleur    Q = Matériau    F7/Esc = Quitter", "Clique ESQ = Aplicar    R = Pintar/Textura    E = Cor    Q = Material    F7/Esc = Sair" } },
            { "paint_material", new[] { "MATERIAL", "MATERIAL", "材质", "МАТЕРИАЛ", "MATÉRIAU", "MATERIAL" } },
            { "only_struct",   new[] { "(sólo estructuras)", "(structures only)", "（仅结构）", "(только строения)", "(structures seulement)", "(só estruturas)" } },

            { "fd_hint",       new[] {
                "Mantené CLICK IZQ y barré para dibujar una línea   ·   Click DER / Esc = salir",
                "Hold L-CLICK and sweep to draw a line   ·   R-Click / Esc = exit",
                "按住左键并滑动以画线   ·   右键 / Esc = 退出",
                "Удерживайте ЛКМ и ведите, чтобы рисовать   ·   ПКМ / Esc = выход",
                "Maintenez le clic G et balayez pour dessiner   ·   Clic D / Esc = quitter", "Segure o CLIQUE ESQ e arraste para desenhar uma linha   ·   Clique DIR / Esc = sair" } },

            // Casa / dormir
            { "house_title",  new[] { "Tu Casa", "Your House", "你的房子", "Твой дом", "Ta maison", "Sua Casa" } },
            { "sleep_morning",new[] { "Dormir hasta la mañana", "Sleep until morning", "睡到早晨", "Спать до утра", "Dormir jusqu'au matin", "Dormir até de manhã" } },
            { "sleep_night",  new[] { "Dormir hasta la noche", "Sleep until night", "睡到夜晚", "Спать до ночи", "Dormir jusqu'à la nuit", "Dormir até de noite" } },
            { "sleep_6h",     new[] { "Dormir 6 horas", "Sleep 6 hours", "睡 6 小时", "Спать 6 часов", "Dormir 6 heures", "Dormir 6 horas" } },
            { "exit",         new[] { "Salir", "Exit", "退出", "Выход", "Quitter", "Sair" } },
            { "prompt_sleep", new[] { "DORMIR", "SLEEP", "睡觉", "СПАТЬ", "DORMIR", "DORMIR" } },
            { "prompt_open",  new[] { "ABRIR", "OPEN", "打开", "ОТКРЫТЬ", "OUVRIR", "ABRIR" } },
            { "prompt_close", new[] { "CERRAR", "CLOSE", "关闭", "ЗАКРЫТЬ", "FERMER", "FECHAR" } },
            // Pestañas / botones
            { "hdr_structures", new[] { "ESTRUCTURAS", "STRUCTURES", "结构", "СТРОЕНИЯ", "STRUCTURES", "ESTRUTURAS" } },
            { "hdr_freebuild",  new[] { "CONSTRUCCIÓN LIBRE", "FREE BUILD", "自由建造", "СВОБОДНОЕ СТРОИТЕЛЬСТВО", "CONSTRUCTION LIBRE", "CONSTRUÇÃO LIVRE" } },
            { "hdr_blocks",     new[] { "BLOQUES", "BLOCKS", "方块", "БЛОКИ", "BLOCS", "BLOCOS" } },
            { "btn_changemat",  new[] { "Cambiar Material / Pintar (F7)", "Change Material / Paint (F7)", "更换材质 / 上色 (F7)", "Сменить материал / Покрасить (F7)", "Changer matériau / Peindre (F7)", "Trocar Material / Pintar (F7)" } },
            { "btn_drawfloor",  new[] { "Dibujar Suelo a Mano", "Draw Floor by Hand", "手绘地板", "Нарисовать пол", "Dessiner un sol", "Desenhar Piso à Mão" } },
            { "btn_freedraw",   new[] { "Free Draw — dibujo 2D a mano", "Free Draw — 2D drawing", "自由绘制 — 2D", "Свободный рисунок — 2D", "Dessin libre — 2D", "Free Draw — desenho 2D à mão" } },
            { "btn_polygon",    new[] { "Forma Irregular — puntos → rellenar", "Irregular Shape — points → fill", "不规则形状 — 点→填充", "Неправильная форма — точки→заливка", "Forme irrégulière — points→remplir", "Forma Irregular — pontos → preencher" } },
            { "btn_remove",     new[] { "Modo Quitar — romper lo que mires (F9)", "Remove Mode — break what you aim at (F9)", "移除模式 (F9)", "Режим удаления (F9)", "Mode Retirer (F9)", "Modo Remover — quebra o que você olhar (F9)" } },
            // Categorías de estructuras
            { "cat_Wall",       new[] { "Muros", "Walls", "墙", "Стены", "Murs", "Paredes" } },
            { "cat_HalfWall",   new[] { "Semi-muros", "Half Walls", "半墙", "Полустены", "Demi-murs", "Meias-paredes" } },
            { "cat_Door",       new[] { "Puertas", "Doors", "门", "Двери", "Portes", "Portas" } },
            { "cat_Window",     new[] { "Ventanas", "Windows", "窗", "Окна", "Fenêtres", "Janelas" } },
            { "cat_Floor",      new[] { "Suelos", "Floors", "地板", "Полы", "Sols", "Pisos" } },
            { "cat_Roof",       new[] { "Techos", "Roofs", "屋顶", "Крыши", "Toits", "Telhados" } },
            { "cat_Stairs",     new[] { "Escaleras", "Stairs", "楼梯", "Лестницы", "Escaliers", "Escadas" } },
            { "cat_Fence",      new[] { "Cercas", "Fences", "栅栏", "Заборы", "Clôtures", "Cercas" } },
            { "cat_Pillar",     new[] { "Columnas", "Pillars", "柱子", "Колонны", "Piliers", "Colunas" } },
            { "cat_Bridge",     new[] { "Puentes", "Bridges", "桥", "Мосты", "Ponts", "Pontes" } },
            { "cat_Decoration", new[] { "Decoración", "Decoration", "装饰", "Декор", "Décoration", "Decoração" } },

            { "place_keys",    new[] {
                "Click IZQ = Colocar     Rueda / R = Rotar     Click DER / Esc = Cancelar",
                "L-Click = Place     Wheel / R = Rotate     R-Click / Esc = Cancel",
                "左键 = 放置     滚轮 / R = 旋转     右键 / Esc = 取消",
                "ЛКМ = Поставить     Колесо / R = Поворот     ПКМ / Esc = Отмена",
                "Clic G = Placer     Molette / R = Rotation     Clic D / Esc = Annuler", "Clique ESQ = Colocar     Roda / R = Girar     Clique DIR / Esc = Cancelar" } },

            // ---- Nombres de PLOTS (tipos de parcela) ----
            { "plot_Corral",      new[]{ "Corral", "Slime Corral", "粘液围栏", "Загон для слаймов", "Enclos à slimes", "Curral" } },
            { "plot_Garden",      new[]{ "Jardín", "Garden Patch", "花园", "Сад", "Jardin", "Jardim" } },
            { "plot_Coop",        new[]{ "Gallinero", "Chicken Coop", "鸡舍", "Курятник", "Poulailler", "Galinheiro" } },
            { "plot_Silo",        new[]{ "Silo", "Storage Silo", "储存仓", "Силос", "Silo de stockage", "Silo" } },
            { "plot_Incinerator", new[]{ "Incinerador", "Incinerator", "焚烧炉", "Инсинератор", "Incinérateur", "Incinerador" } },
            { "plot_Pond",        new[]{ "Estanque", "Water Pond", "池塘", "Пруд", "Étang", "Lago" } },
            { "plot_House",       new[]{ "Casa Ranchera", "Rancher's House", "牧场主房屋", "Дом фермера", "Maison du fermier", "Casa do Rancho" } },
            { "plot_Empty",       new[]{ "Vacío", "Empty", "空", "Пустой", "Vide", "Vazio" } },

            // ---- Estructuras tradicionales ----
            { "struct_wooden_stairs",  new[]{ "Escaleras de Madera", "Wooden Stairs", "木楼梯", "Деревянная лестница", "Escaliers en bois", "Escada de Madeira" } },
            { "struct_stone_stairs",   new[]{ "Escaleras de Piedra", "Stone Stairs", "石楼梯", "Каменная лестница", "Escaliers en pierre", "Escada de Pedra" } },
            { "struct_wooden_wall",    new[]{ "Pared de Madera", "Wooden Wall", "木墙", "Деревянная стена", "Mur en bois", "Parede de Madeira" } },
            { "struct_stone_wall",     new[]{ "Pared de Piedra", "Stone Wall", "石墙", "Каменная стена", "Mur en pierre", "Parede de Pedra" } },
            { "struct_wooden_fence",   new[]{ "Cerca de Madera", "Wooden Fence", "木栅栏", "Деревянный забор", "Clôture en bois", "Cerca de Madeira" } },
            { "struct_wooden_roof",    new[]{ "Techo de Madera", "Wooden Roof", "木屋顶", "Деревянная крыша", "Toit en bois", "Telhado de Madeira" } },
            { "struct_tile_roof",      new[]{ "Techo de Tejas", "Tile Roof", "瓦屋顶", "Черепичная крыша", "Toit en tuiles", "Telhado de Telhas" } },
            { "struct_wood_platform",  new[]{ "Plataforma de Madera", "Wood Platform", "木平台", "Деревянная платформа", "Plateforme en bois", "Plataforma de Madeira" } },
            { "struct_stone_platform", new[]{ "Plataforma de Piedra", "Stone Platform", "石平台", "Каменная платформа", "Plateforme en pierre", "Plataforma de Pedra" } },
            { "struct_bench",          new[]{ "Banco", "Bench", "长凳", "Скамейка", "Banc", "Banco" } },
            { "struct_lamp_post",      new[]{ "Farola", "Lamp Post", "路灯", "Фонарный столб", "Lampadaire", "Poste de Luz" } },
            { "struct_sign_post",      new[]{ "Cartel", "Sign Post", "指示牌", "Указатель", "Panneau", "Placa" } },
            { "struct_brick_wall",     new[]{ "Pared de Ladrillo", "Brick Wall", "砖墙", "Кирпичная стена", "Mur en briques", "Parede de Tijolo" } },
            { "struct_granite_wall",   new[]{ "Pared de Granito", "Granite Wall", "花岗岩墙", "Гранитная стена", "Mur en granit", "Parede de Granito" } },
            { "struct_marble_floor",   new[]{ "Piso de Mármol", "Marble Floor", "大理石地板", "Мраморный пол", "Sol en marbre", "Piso de Mármore" } },
            { "struct_stone_pillar",   new[]{ "Pilar de Piedra", "Stone Pillar", "石柱", "Каменная колонна", "Pilier en pierre", "Pilar de Pedra" } },
            { "struct_wood_pillar",    new[]{ "Pilar de Madera", "Wood Pillar", "木柱", "Деревянная колонна", "Pilier en bois", "Pilar de Madeira" } },
            { "struct_ramp",           new[]{ "Rampa de Madera", "Wooden Ramp", "木坡道", "Деревянная рампа", "Rampe en bois", "Rampa de Madeira" } },
            { "struct_archway",        new[]{ "Arco de Piedra", "Stone Archway", "石拱门", "Каменная арка", "Arche en pierre", "Arco de Pedra" } },
            { "struct_crate",          new[]{ "Cajón de Madera", "Wooden Crate", "木箱", "Деревянный ящик", "Caisse en bois", "Caixote de Madeira" } },
            { "struct_window_lattice", new[]{ "Ventana con Celosía", "Window Lattice", "格子窗", "Решётчатое окно", "Fenêtre à treillis", "Janela com Treliça" } },
            { "struct_bridge",         new[]{ "Puente de Madera", "Wooden Bridge", "木桥", "Деревянный мост", "Pont en bois", "Ponte de Madeira" } },
            { "struct_watchtower",     new[]{ "Torre de Vigía", "Watch Tower", "瞭望塔", "Сторожевая башня", "Tour de guet", "Torre de Vigia" } },

            // ---- Estructuras por receta (Add) ----
            { "struct_w_concrete",    new[]{ "Muro Hormigón", "Concrete Wall", "混凝土墙", "Бетонная стена", "Mur en béton", "Muro de Concreto" } },
            { "struct_w_cobble",      new[]{ "Muro Adoquín", "Cobblestone Wall", "鹅卵石墙", "Булыжная стена", "Mur en pavés", "Muro de Paralelepípedo" } },
            { "struct_w_sandstone",   new[]{ "Muro Arenisca", "Sandstone Wall", "砂岩墙", "Песчаниковая стена", "Mur en grès", "Muro de Arenito" } },
            { "struct_w_marble",      new[]{ "Muro Mármol", "Marble Wall", "大理石墙", "Мраморная стена", "Mur en marbre", "Muro de Mármore" } },
            { "struct_w_slate",       new[]{ "Muro Pizarra", "Slate Wall", "板岩墙", "Сланцевая стена", "Mur en ardoise", "Muro de Ardósia" } },
            { "struct_hw_wood",       new[]{ "Semi-muro Madera", "Wood Half Wall", "木半墙", "Деревянная полустена", "Demi-mur en bois", "Meia-parede de Madeira" } },
            { "struct_hw_stone",      new[]{ "Semi-muro Piedra", "Stone Half Wall", "石半墙", "Каменная полустена", "Demi-mur en pierre", "Meia-parede de Pedra" } },
            { "struct_hw_brick",      new[]{ "Semi-muro Ladrillo", "Brick Half Wall", "砖半墙", "Кирпичная полустена", "Demi-mur en briques", "Meia-parede de Tijolo" } },
            { "struct_door_wood",     new[]{ "Puerta Madera", "Wooden Door", "木门", "Деревянная дверь", "Porte en bois", "Porta de Madeira" } },
            { "struct_door_stone",    new[]{ "Puerta Piedra", "Stone Door", "石门", "Каменная дверь", "Porte en pierre", "Porta de Pedra" } },
            { "struct_door_arch",     new[]{ "Arco con Puerta", "Arch Doorway", "拱门入口", "Арочный проём", "Porte cintrée", "Arco com Porta" } },
            { "struct_door_double",   new[]{ "Puerta Doble", "Double Door", "双开门", "Двойная дверь", "Porte double", "Porta Dupla" } },
            { "struct_win_wood",      new[]{ "Ventana Madera", "Wooden Window", "木窗", "Деревянное окно", "Fenêtre en bois", "Janela de Madeira" } },
            { "struct_win_brick",     new[]{ "Ventana Ladrillo", "Brick Window", "砖窗", "Кирпичное окно", "Fenêtre en briques", "Janela de Tijolo" } },
            { "struct_win_big",       new[]{ "Ventanal", "Large Window", "大窗户", "Большое окно", "Grande fenêtre", "Janelão" } },
            { "struct_f_marble",      new[]{ "Piso Mármol", "Marble Flooring", "大理石地板", "Мраморный пол", "Revêtement en marbre", "Piso de Mármore" } },
            { "struct_f_concrete",    new[]{ "Piso Hormigón", "Concrete Flooring", "混凝土地板", "Бетонный пол", "Revêtement en béton", "Piso de Concreto" } },
            { "struct_f_cobble",      new[]{ "Piso Adoquín", "Cobblestone Flooring", "鹅卵石地板", "Булыжный пол", "Revêtement en pavés", "Piso de Paralelepípedo" } },
            { "struct_f_sandstone",   new[]{ "Piso Arenisca", "Sandstone Flooring", "砂岩地板", "Песчаниковый пол", "Revêtement en grès", "Piso de Arenito" } },
            { "struct_f_grass",       new[]{ "Piso Césped", "Grass Flooring", "草地地板", "Травяной пол", "Revêtement en herbe", "Piso de Grama" } },
            { "struct_f_dirt",        new[]{ "Piso Tierra", "Dirt Flooring", "土地板", "Земляной пол", "Revêtement en terre", "Piso de Terra" } },
            { "struct_f_slate",       new[]{ "Piso Pizarra", "Slate Flooring", "板岩地板", "Сланцевый пол", "Revêtement en ardoise", "Piso de Ardósia" } },
            { "struct_roof_flat_wood", new[]{ "Techo Plano Madera", "Flat Wood Roof", "平木屋顶", "Плоская деревянная крыша", "Toit plat en bois", "Telhado Plano de Madeira" } },
            { "struct_roof_slate_gable", new[]{ "Techo Pizarra", "Slate Gable Roof", "板岩山墙屋顶", "Двускатная сланцевая крыша", "Toit à pignon en ardoise", "Telhado de Ardósia" } },
            { "struct_pillar_marble", new[]{ "Pilar Mármol", "Marble Pillar", "大理石柱", "Мраморная колонна", "Pilier en marbre", "Pilar de Mármore" } },
            { "struct_pillar_brick",  new[]{ "Pilar Ladrillo", "Brick Pillar", "砖柱", "Кирпичная колонна", "Pilier en briques", "Pilar de Tijolo" } },
            { "struct_fence_iron",    new[]{ "Cerca Hierro", "Iron Fence", "铁栅栏", "Железный забор", "Clôture en fer", "Cerca de Ferro" } },
            { "struct_fence_stone_low", new[]{ "Murete Piedra", "Low Stone Wall", "低石墙", "Низкая каменная стена", "Petit mur en pierre", "Mureta de Pedra" } },
            { "struct_barrel",        new[]{ "Barril", "Barrel", "木桶", "Бочка", "Tonneau", "Barril" } },
            { "struct_table",         new[]{ "Mesa", "Table", "桌子", "Стол", "Table", "Mesa" } },
            { "struct_planter",       new[]{ "Maceta", "Planter", "花盆", "Кашпо", "Pot de fleurs", "Vaso" } },
            { "struct_statue",        new[]{ "Estatua", "Statue", "雕像", "Статуя", "Statue", "Estátua" } },
            { "struct_column_short",  new[]{ "Columna Corta", "Short Column", "短柱", "Короткая колонна", "Colonne courte", "Coluna Curta" } },
            { "struct_street_lamp",   new[]{ "Farola Doble", "Street Lamp", "路灯", "Уличный фонарь", "Lampadaire double", "Poste Duplo" } },
            { "struct_well",          new[]{ "Pozo", "Well", "水井", "Колодец", "Puits", "Poço" } },
            { "struct_fountain",      new[]{ "Fuente", "Fountain", "喷泉", "Фонтан", "Fontaine", "Fonte" } },
            { "struct_bench_wood",    new[]{ "Banco de Madera", "Wooden Bench", "木长凳", "Деревянная скамейка", "Banc en bois", "Banco de Madeira" } },
            { "struct_bench_stone",   new[]{ "Banco de Piedra", "Stone Bench", "石长凳", "Каменная скамейка", "Banc en pierre", "Banco de Pedra" } },
            { "struct_crate_stack",   new[]{ "Pila de Cajas", "Crate Stack", "木箱堆", "Стопка ящиков", "Pile de caisses", "Pilha de Caixotes" } },
            { "struct_barrel_stack",  new[]{ "Pila de Barriles", "Barrel Stack", "木桶堆", "Стопка бочек", "Pile de tonneaux", "Pilha de Barris" } },
            { "struct_flower_box",    new[]{ "Jardinera", "Flower Box", "花箱", "Цветочный ящик", "Jardinière", "Floreira" } },
            { "struct_mailbox",       new[]{ "Buzón", "Mailbox", "邮箱", "Почтовый ящик", "Boîte aux lettres", "Caixa de Correio" } },
            { "struct_signpost",      new[]{ "Cartel Indicador", "Signpost", "路标", "Указатель", "Poteau indicateur", "Placa de Sinalização" } },
            { "struct_gazebo",        new[]{ "Glorieta", "Gazebo", "凉亭", "Беседка", "Gazebo", "Coreto" } },
            { "struct_torch",         new[]{ "Antorcha", "Torch", "火炬", "Факел", "Torche", "Tocha" } },
            { "struct_brazier",       new[]{ "Pebetero", "Brazier", "火盆", "Жаровня", "Brasier", "Braseiro" } },
            { "struct_cart",          new[]{ "Carro", "Cart", "推车", "Телега", "Chariot", "Carroça" } },
            { "struct_anvil",         new[]{ "Yunque", "Anvil", "铁砧", "Наковальня", "Enclume", "Bigorna" } },
            { "struct_bird_bath",     new[]{ "Pila para Pájaros", "Bird Bath", "鸟浴盆", "Птичья купальня", "Bain d'oiseaux", "Bebedouro de Pássaros" } },
            { "struct_clock_tower",   new[]{ "Torre del Reloj", "Clock Tower", "钟楼", "Часовая башня", "Tour de l'horloge", "Torre do Relógio" } },
            { "struct_pergola",       new[]{ "Pérgola", "Pergola", "藤架", "Пергола", "Pergola", "Pérgola" } },
            { "struct_market_stall",  new[]{ "Puesto de Mercado", "Market Stall", "市场摊位", "Рыночный прилавок", "Étal de marché", "Barraca de Mercado" } },
            { "struct_bookshelf",     new[]{ "Estantería", "Bookshelf", "书架", "Книжный шкаф", "Bibliothèque", "Estante" } },
            { "struct_bed",           new[]{ "Cama (Dormir)", "Bed (Sleep)", "床（睡觉）", "Кровать (Сон)", "Lit (Dormir)", "Cama (Dormir)" } },
            // Casas procedurales
            { "struct_tent_house", new[]{ "Carpa", "Tent House", "帐篷屋", "Палатка", "Tente", "Barraca" } },
            { "struct_house_cabin",   new[]{ "Cabaña de Madera", "Wooden Cabin", "木屋", "Деревянная хижина", "Cabane en bois", "Cabana de Madeira" } },
            { "struct_house_cottage", new[]{ "Casa de Ladrillo", "Brick Cottage", "砖屋", "Кирпичный коттедж", "Maison en briques", "Casa de Tijolo" } },
            // Suelo a medida / trazo
            { "struct_free_floor",    new[]{ "Suelo a Medida", "Custom Floor", "自定义地板", "Пользовательский пол", "Sol personnalisé", "Piso sob Medida" } },
            { "struct_free_cube",     new[]{ "Trazo", "Stroke", "笔触", "Штрих", "Trait", "Traço" } },
            // Botones / encabezados del menú principal
            { "hdr_plots_buy",   new[]{ "PLOTS PARA COMPRAR", "PLOTS TO BUY", "地块购买", "УЧАСТКИ ДЛЯ ПОКУПКИ", "PARCELLES À ACHETER", "PARCELAS PARA COMPRAR" } },
            { "hdr_houses",      new[]{ "PREFABS", "PREFABS", "预制件", "ЗАГОТОВКИ", "PRÉFABS", "PREFABS" } },
            // Prefabs (pestaña de selección y guardado de múltiples objetos)
            { "prefab_select_save", new[]{ "Selección y Guardado  (Prefab)", "Select & Save  (Prefab)", "选择并保存（预制件）", "Выбрать и сохранить (заготовка)", "Sélection et sauvegarde (préfab)", "Seleção e Salvamento  (Prefab)" } },
            { "prefab_select_tip",  new[]{ "Seleccioná un área con la mira (2 esquinas + altura, Enter para OK) y guardá todo lo construido ahí como un prefab con su precio.", "Select an area with your aim (2 corners + height, Enter to confirm) and save everything built there as a prefab with its price.", "用准星选择区域（2个角+高度，回车确认），将其中建造的一切保存为预制件。", "Выделите область прицелом (2 угла + высота, Enter — ОК) и сохраните всё построенное как заготовку с ценой.", "Sélectionnez une zone avec la visée (2 coins + hauteur, Entrée pour OK) et sauvegardez tout comme préfab.", "Selecione uma área com a mira (2 cantos + altura, Enter para OK) e salve tudo que estiver construído ali como um prefab com seu preço." } },
            { "prefab_saved_list",  new[]{ "Prefabs guardados:", "Saved prefabs:", "已保存的预制件：", "Сохранённые заготовки:", "Préfabs sauvegardés :", "Prefabs salvos:" } },
            { "prefab_none_yet",    new[]{ "(ninguno todavía — usá el botón de arriba)", "(none yet — use the button above)", "（暂无 — 请使用上方按钮）", "(пока нет — используйте кнопку выше)", "(aucun — utilisez le bouton ci-dessus)", "(nenhum ainda — use o botão acima)" } },
            { "prefab_place_tip",   new[]{ "Click para colocar este prefab (aparece una preview siguiendo la mira).", "Click to place this prefab (a preview follows your aim).", "点击放置此预制件（预览跟随准星）。", "Нажмите, чтобы разместить (превью следует за прицелом).", "Cliquez pour placer ce préfab (un aperçu suit la visée).", "Clique para colocar este prefab (aparece uma prévia seguindo a mira)." } },
            { "prefab_open_folder", new[]{ "Abrir carpeta de prefabs", "Open prefabs folder", "打开预制件文件夹", "Открыть папку заготовок", "Ouvrir le dossier des préfabs", "Abrir pasta de prefabs" } },
            { "prefab_pieces",      new[]{ "pzs", "pcs", "件", "шт", "pcs", "pçs" } },
            { "pf_place",   new[]{ "Colocar '{0}'  ·  {1} NB  ·  [Click] colocar  ·  [Click der] cancelar", "Place '{0}'  ·  {1} NB  ·  [Click] place  ·  [R-Click] cancel", "放置 '{0}'  ·  {1} NB  ·  [点击] 放置  ·  [右键] 取消", "Разместить '{0}'  ·  {1} NB  ·  [ЛКМ] разместить  ·  [ПКМ] отмена", "Placer '{0}'  ·  {1} NB  ·  [Clic] placer  ·  [Clic D] annuler", "Colocar '{0}'  ·  {1} NB  ·  [Clique] colocar  ·  [Clique dir.] cancelar" } },
            { "pf_no_money", new[] { "No te alcanza: cuesta {0} NB y tenes {1}.", "Not enough: it costs {0} NB and you have {1}.", "余额不足：需要 {0} NB，你有 {1}。", "Не хватает: стоит {0} NB, у вас {1}.", "Pas assez : coûte {0} NB, vous avez {1}.", "Não dá: custa {0} NB e você tem {1}." } },
            { "pf_pickA",   new[]{ "Prefab: apuntá y [Click] la 1ª esquina  ·  [Click der] cancelar", "Prefab: aim and [Click] the 1st corner  ·  [R-Click] cancel", "预制件：瞄准并[点击]第一个角  ·  [右键] 取消", "Заготовка: наведитесь и [ЛКМ] 1-й угол  ·  [ПКМ] отмена", "Préfab : visez et [Clic] le 1er coin  ·  [Clic D] annuler", "Prefab: mire e [Clique] no 1º canto  ·  [Clique dir.] cancelar" } },
            { "pf_pickB",   new[]{ "1ª esquina puesta  ·  [Click] la 2ª esquina (ancho/largo)", "1st corner set  ·  [Click] the 2nd corner (width/length)", "已设第一个角  ·  [点击] 第二个角（宽/长）", "1-й угол задан  ·  [ЛКМ] 2-й угол (ширина/длина)", "1er coin posé  ·  [Clic] le 2e coin (largeur/longueur)", "1º canto marcado  ·  [Clique] no 2º canto (largura/comprimento)" } },
            { "pf_pickH",   new[]{ "Mirá hacia ARRIBA para marcar la altura  ·  [Click] fijar altura", "Look UP to set the height  ·  [Click] set height", "向上看以设定高度  ·  [点击] 确定高度", "Смотрите ВВЕРХ, чтобы задать высоту  ·  [ЛКМ] задать", "Regardez vers le HAUT pour la hauteur  ·  [Clic] valider", "Olhe para CIMA para marcar a altura  ·  [Clique] fixar altura" } },
            { "pf_ready",   new[]{ "Área lista ({0}×{1}×{2})  ·  [ENTER] guardar prefab  ·  [Click der] cancelar", "Area ready ({0}×{1}×{2})  ·  [ENTER] save prefab  ·  [R-Click] cancel", "区域就绪 ({0}×{1}×{2})  ·  [回车] 保存预制件  ·  [右键] 取消", "Область готова ({0}×{1}×{2})  ·  [ENTER] сохранить  ·  [ПКМ] отмена", "Zone prête ({0}×{1}×{2})  ·  [ENTER] sauvegarder  ·  [Clic D] annuler", "Área pronta ({0}×{1}×{2})  ·  [ENTER] salvar prefab  ·  [Clique dir.] cancelar" } },
            { "pf_name",    new[]{ "Escribí el nombre de tu prefab:", "Type your prefab's name:", "输入预制件名称：", "Введите имя заготовки:", "Nom de votre préfab :", "Escreva o nome do seu prefab:" } },
            { "btn_cancel", new[]{ "Cancelar", "Cancel", "取消", "Отмена", "Annuler", "Cancelar" } },
            // SceneBuilder (pestaña Escena)
            { "scb_title",    new[]{ "SceneBuilder — {0} modelos · {1} zonas", "SceneBuilder — {0} models · {1} zones", "SceneBuilder — {0} 个模型 · {1} 个区域", "SceneBuilder — {0} моделей · {1} зон", "SceneBuilder — {0} modèles · {1} zones", "SceneBuilder — {0} modelos · {1} zonas" } },
            { "scb_help",     new[]{ "◄ ► cambia de ZONA · abajo elegís la categoría.", "◄ ► switch ZONE · pick the category below.", "◄ ► 切换区域 · 在下方选择类别。", "◄ ► сменить ЗОНУ · выберите категорию ниже.", "◄ ► changer de ZONE · choisissez la catégorie en bas.", "◄ ► muda de ZONA · embaixo você escolhe a categoria." } },
            { "scb_scanning", new[]{ "Escaneando el mundo…\nEntrá al rancho y esperá unos segundos, después reabrí el menú.", "Scanning the world…\nEnter the ranch and wait a few seconds, then reopen the menu.", "正在扫描世界…\n进入牧场等待几秒，然后重新打开菜单。", "Сканирование мира…\nВойдите на ранчо, подождите пару секунд и снова откройте меню.", "Analyse du monde…\nEntrez au ranch, attendez quelques secondes, puis rouvrez le menu.", "Escaneando o mundo…\nEntre no rancho e espere alguns segundos, depois reabra o menu." } },
            { "scb_zonelabel", new[]{ "{0}  ·  {1} mod  ({2}/{3})", "{0}  ·  {1} mdl  ({2}/{3})", "{0}  ·  {1} 个  ({2}/{3})", "{0}  ·  {1} мдл  ({2}/{3})", "{0}  ·  {1} mdl  ({2}/{3})", "{0}  ·  {1} mod  ({2}/{3})" } },
            { "scb_inworld",  new[]{ "×{0} en el mundo", "×{0} in the world", "×{0} 在世界中", "×{0} в мире", "×{0} dans le monde", "×{0} no mundo" } },
            { "scb_empty",    new[]{ "(vacío)", "(empty)", "（空）", "(пусто)", "(vide)", "(vazio)" } },
            // Copia local de los modelos cargados, no guardado de la partida.
            { "scb_cache_all", new[]{ "Guardar catálogo en disco", "Cache catalog on disk", "缓存模型目录", "Сохранить каталог", "Mettre en cache le catalogue", "Salvar catálogo em disco" } },
            { "scb_cache_stop", new[]{ "Detener guardado del catálogo", "Stop caching catalog", "停止缓存", "Остановить запись", "Arrêter la mise en cache", "Parar de salvar catálogo" } },
            { "scb_cache_progress", new[]{ "Revisados {0}/{1} · Guardados {2}", "Checked {0}/{1} · Saved {2}", "已检查 {0}/{1} · 已保存 {2}", "Проверено {0}/{1} · Сохранено {2}", "Vérifiés {0}/{1} · Enregistrés {2}", "Verificados {0}/{1} · Salvos {2}" } },
            { "scb_water", new[]{ "Colocar agua", "Place water", "放置水面", "Добавить воду", "Placer de l’eau", "Colocar água" } },
            { "scb_lava", new[]{ "Colocar lava", "Place lava", "放置熔岩", "Добавить лаву", "Placer de la lave", "Colocar lava" } },
            { "scb_save_btn",  new[]{ "Guardar modelos cargados", "Save loaded models", "保存已加载模型", "Сохранить загруженные модели", "Sauver les modèles chargés", "Salvar modelos carregados" } },
            { "scb_tex_btn",   new[]{ "Actualizar texturas", "Refresh textures", "刷新纹理", "Обновить текстуры", "Rafraîchir textures", "Atualizar texturas" } },
            { "scb_working",   new[]{ "Procesando en segundo plano… {0}/{1} (podés seguir jugando)", "Processing in background… {0}/{1} (keep playing)", "后台处理中… {0}/{1}（可继续游戏）", "Обработка в фоне… {0}/{1} (можно играть)", "Traitement en arrière-plan… {0}/{1} (continuez à jouer)", "Processando em segundo plano… {0}/{1} (pode continuar jogando)" } },
            { "scb_del_btn",     new[]{ "Reiniciar catálogo/texturas", "Reset catalog/textures", "重置目录/纹理", "Сброс каталога/текстур", "Réinit. catalogue/textures", "Reiniciar catálogo/texturas" } },
            { "scb_del_confirm", new[]{ "⚠ ¿SEGURO? Clic otra vez (lo construido se conserva)", "⚠ SURE? Click again (your builds are kept)", "⚠ 确定？再次点击（你的建造会保留）", "⚠ ТОЧНО? Ещё раз (постройки сохранятся)", "⚠ SÛR ? Cliquez encore (vos constructions restent)", "⚠ TEM CERTEZA? Clique de novo (o que foi construído se mantém)" } },
            { "scb_del_title",  new[]{ "Reiniciar catálogo/texturas", "Reset catalog/textures", "重置目录/纹理", "Сброс каталога/текстур", "Réinitialiser catalogue/textures", "Reiniciar catálogo/texturas" } },
            { "scb_del_q", new[] { "¿Borrar la caché de modelos, materiales, texturas y miniaturas? Tus construcciones se conservan. «Guardar modelos cargados» reactiva la caché.", "Clear cached models, materials, textures and thumbnails? Your builds are kept. Save loaded models to resume caching.", "清除模型、材质、纹理和缩略图缓存？保留建筑。保存已加载模型可恢复缓存。", "Удалить кэш моделей, материалов, текстур и миниатюр? Постройки сохранятся.", "Effacer les modèles, matériaux, textures et miniatures en cache ? Vos constructions restent.", "Apagar modelos, materiais, texturas e miniaturas em cache? As construções ficam." } },
            { "scb_del_no",     new[]{ "Cancelar", "Cancel", "取消", "Отмена", "Annuler", "Cancelar" } },
            { "scb_del_yes",    new[]{ "Sí, reiniciar", "Yes, reset", "是，重置", "Да, сбросить", "Oui, réinitialiser", "Sim, reiniciar" } },
            { "pf_hints_toggle", new[]{ "Mostrar consejos de prefabs", "Show prefab hints", "显示预制件提示", "Показывать подсказки префабов", "Afficher les conseils de préfabriqués", "Mostrar dicas de prefabs" } },
            { "scb_tool_btn",  new[]{ "Herramienta de escena (editar colocados)", "Scene Tool (edit placed)", "场景工具（编辑已放置）", "Инструмент сцены (ред. размещённое)", "Outil de scène (éditer le placé)", "Ferramenta de cena (editar colocados)" } },
            { "scb_del_tool_btn", new[]{ "Borrar modelos de escena", "Delete scene models", "删除场景模型", "Удалить modelos", "Supprimer modèles", "Apagar modelos de cena" } },
            // HUD de los editores de escena (colocar / herramienta)
            { "sbt_mode_free",   new[]{ "LIBRE", "FREE", "自由", "СВОБОДНО", "LIBRE", "LIVRE" } },
            { "sbt_mode_move",   new[]{ "MOVER", "MOVE", "移动", "ПЕРЕМЕЩ.", "DÉPLACER", "MOVER" } },
            { "sbt_mode_rotate", new[]{ "ROTAR", "ROTATE", "旋转", "ПОВОРОТ", "ROTATION", "GIRAR" } },
            { "sbt_mode_scale",  new[]{ "ESCALA", "SCALE", "缩放", "МАСШТАБ", "ÉCHELLE", "ESCALA" } },
            { "sbt_editing",     new[]{ "EDITANDO · ", "EDITING · ", "编辑中 · ", "РЕДАКТ. · ", "ÉDITION · ", "EDITANDO · " } },
            { "sbt_l1",          new[]{
                "{0}'{1}'   ×{2}   ·   MODO: {3}   ·   [1] mover  [2] rotar  [3] libre  [4] escala   ·   Q/Z girar   ·   Ctrl+D duplicar   ·   [Enter] listo   ·   grilla {4} [B]",
                "{0}'{1}'   ×{2}   ·   MODE: {3}   ·   [1] move  [2] rotate  [3] free  [4] scale   ·   Q/Z turn   ·   Ctrl+D duplicate   ·   [Enter] done   ·   grid {4} [B]",
                "{0}'{1}'   ×{2}   ·   模式: {3}   ·   [1] 移动  [2] 旋转  [3] 自由   ·   Q/E 转向   ·   [Enter] 完成   ·   网格 {4} [B]",
                "{0}'{1}'   ×{2}   ·   РЕЖИМ: {3}   ·   [1] двиг.  [2] поворот  [3] свободно   ·   Q/E крутить   ·   [Enter] готово   ·   сетка {4} [B]",
                "{0}'{1}'   ×{2}   ·   MODE : {3}   ·   [1] déplacer  [2] pivoter  [3] libre   ·   Q/E tourner   ·   [Entrée] fini   ·   grille {4} [B]", "{0}'{1}'   ×{2}   ·   MODO: {3}   ·   [1] mover  [2] girar  [3] livre   ·   Q/E girar   ·   [Enter] pronto   ·   grade {4} [B]" } },
            { "sbt_hint_rotate", new[]{
                "ROTAR: apuntá un anillo con la mira, mantené [Click] y movés el mouse (rojo X · verde Y · azul Z) · Backspace reset",
                "ROTATE: aim a ring with the crosshair, hold [Click] and move the mouse (red X · green Y · blue Z) · Backspace reset",
                "旋转：用准星对准一个圆环，按住[点击]并移动鼠标（红X·绿Y·蓝Z）· Backspace 重置",
                "ПОВОРОТ: наведите прицел на кольцо, зажмите [Клик] и двигайте мышь (крас. X · зел. Y · син. Z) · Backspace сброс",
                "ROTATION : visez un anneau avec le viseur, maintenez [Clic] et bougez la souris (rouge X · vert Y · bleu Z) · Backspace réinit.", "GIRAR: mire um anel, segure [Clique] e mova o mouse (vermelho X · verde Y · azul Z) · Backspace reseta" } },
            { "sbt_hint_move",   new[]{
                "MOVER: apuntá una flecha con la mira, mantené [Click] y movés el mouse · flechas ↑/↓ altura",
                "MOVE: aim an arrow with the crosshair, hold [Click] and move the mouse · arrows ↑/↓ height",
                "移动：用准星对准一个箭头，按住[点击]并移动鼠标 · 方向键↑/↓ 高度",
                "ПЕРЕМЕЩ.: наведите прицел на стрелку, зажмите [Клик] и двигайте мышь · стрелки ↑/↓ высота",
                "DÉPLACER : visez une flèche, maintenez [Clic] et bougez la souris · flèches ↑/↓ hauteur", "MOVER: mire uma seta, segure [Clique] e mova o mouse · setas ↑/↓ altura" } },
            { "sbt_hint_scale",  new[]{
                "ESCALA: arrastrá un cubo de una cara para acortar/alargar solo ese lado (el opuesto queda fijo) · WASD y salto andan · RMB mira",
                "SCALE: drag a face cube to shorten/lengthen only that side (opposite stays) · WASD and jump work · RMB look",
                "缩放：拖动面方块只拉长/缩短那一侧（对面不动）· WASD和跳跃可用 · 右键视角",
                "МАСШТАБ: тяните куб грани — только эта сторона · WASD и прыжок · ПКМ обзор",
                "ÉCHELLE : tirez un cube de face pour n’allonger que ce côté · WASD et saut · clic D regarder",
                "ESCALA: arraste um cubo da face para encurtar só aquele lado · WASD e pulo · RMB olhar" } },
            { "sbt_hint_free",   new[]{
                "LIBRE: apuntá y [Click] poner · rueda tamaño · flechas ↑/↓ altura · Ctrl+D duplicar",
                "FREE: aim and [Click] to place · wheel = size · arrows ↑/↓ height · Ctrl+D duplicate",
                "自由：对准并[点击]放置 · 滚轮大小 · 方向键↑/↓ 高度",
                "СВОБОДНО: наведите и [Клик] поставить · колесо = размер · стрелки ↑/↓ высота",
                "LIBRE : visez et [Clic] pour placer · molette = taille · flèches ↑/↓ hauteur", "LIVRE: mire e [Clique] para colocar · roda muda o tamanho · setas ↑/↓ altura" } },
            { "sbt_del",   new[]{ " · [Supr] borrar", " · [Del] delete", " · [Del] 删除", " · [Del] удалить", " · [Suppr] supprimer", " · [Del] apagar" } },
            { "sbt_del_mode_title", new[]{ "MODO BORRAR ESCENA", "SCENE DELETE MODE", "场景删除模式", "РЕЖИМ УДАЛЕНИЯ СЦЕНЫ", "MODE SUPPRESSION DE SCÈNE", "MODO APAGAR CENA" } },
            { "sbt_del_mode_hint", new[]{ "Apuntá con la mira y [Click] para borrar · [Esc] salir", "Aim and [Click] to delete · [Esc] exit", "瞄准并[点击]删除 · [Esc]退出", "Наведите и [Клик] чтобы удалить · [Esc] выход", "Visez et [Clic] pour supprimer · [Esc] sortir", "Mire e [Clique] para apagar · [Esc] sair" } },
            { "sbt_fly_cursor", new[]{ " · Mantené clic derecho para mirar · [F/F6] salir del vuelo", " · Hold right click to look · [F/F6] stop flying", " · 按住右键环视 · [F/F6]退出飞行", " · Удерживайте ПКМ для обзора · [F/F6] выход из полёта", " · Maintenez le clic droit pour regarder · [F/F6] quitter le vol", " · Segure o botão direito para olhar · [F/F6] sair do voo" } },
            { "sbt_drop",  new[]{ " · [Esc] soltar", " · [Esc] drop", " · [Esc] 放下", " · [Esc] отпустить", " · [Esc] lâcher", " · [Esc] soltar" } },
            { "sbt_exit",  new[]{ " · [Esc] salir", " · [Esc] exit", " · [Esc] 退出", " · [Esc] выйти", " · [Esc] quitter", " · [Esc] sair" } },
            { "sbt_sel_hover", new[]{ "HERRAMIENTA DE ESCENA · apuntás a '{0}'", "SCENE TOOL · aiming at '{0}'", "场景工具 · 对准 '{0}'", "ИНСТРУМЕНТ СЦЕНЫ · наведено на '{0}'", "OUTIL DE SCÈNE · visée sur '{0}'", "FERRAMENTA DE CENA · você está mirando '{0}'" } },
            { "sbt_sel_none",  new[]{ "HERRAMIENTA DE ESCENA · apuntá con la mira a algo que colocaste", "SCENE TOOL · aim the crosshair at something you placed", "场景工具 · 用准星对准你放置的物体", "ИНСТРУМЕНТ СЦЕНЫ · наведите прицел на размещённое", "OUTIL DE SCÈNE · visez ce que vous avez placé", "FERRAMENTA DE CENA · mire em algo que você colocou" } },
            { "sbt_sel_hint_hover", new[]{
                "[Click] agarrar (mover/rotar · rueda escala · [Supr] borrar · [Enter] listo) · [Esc] salir",
                "[Click] grab (move/rotate · wheel scale · [Del] delete · [Enter] done) · [Esc] exit",
                "[点击] 抓取（移动/旋转·滚轮缩放·[Del]删除·[Enter]完成）· [Esc] 退出",
                "[Клик] взять (двиг./поворот · колесо масштаб · [Del] удалить · [Enter] готово) · [Esc] выход",
                "[Clic] saisir (déplacer/pivoter · molette échelle · [Suppr] supprimer · [Entrée] fini) · [Esc] quitter", "[Clique] pegar (mover/girar · roda escala · [Del] apagar · [Enter] pronto) · [Esc] sair" } },
            { "sbt_sel_hint_none",  new[]{ "[Esc] salir", "[Esc] exit", "[Esc] 退出", "[Esc] выйти", "[Esc] quitter", "[Esc] sair" } },
            { "sbt_sel_hint_hover_del", new[]{
                "[Click] borrar · [Click der] salir",
                "[Click] delete · [Right click] exit",
                "[点击] 删除 · [右键] 退出",
                "[Клик] удалить · [ПКМ] выход",
                "[Clic] supprimer · [Clic droit] quitter", "[Clique] apagar · [Clique dir.] sair" } },

            // ── Mega GUI del Scene Tool (panel de catálogo + barra inferior) ──
            { "st_title",   new[]{ "Modelos de Escena", "Scene Models", "场景模型", "Модели сцены", "Modèles de scène", "Modelos de Cena" } },
            { "st_fav",     new[]{ "Favoritos", "Favorites", "收藏", "Избранное", "Favoris", "Favoritos" } },
            { "st_empty",   new[]{ "No hay modelos acá", "No models here", "这里没有模型", "Здесь нет моделей", "Aucun modèle ici", "Não há modelos aqui" } },
            { "st_group_hdr", new[]{ "CATEGORÍA PRINCIPAL", "MAIN CATEGORY", "主分类", "ОСНОВНАЯ КАТЕГОРИЯ", "CATÉGORIE PRINCIPALE", "CATEGORIA PRINCIPAL" } },

            // ── SlimeSpawner ──
            { "spw_btn",      new[]{ "GENERADOR", "SPAWNER", "生成器", "СПАВНЕР", "GÉNÉRATEUR", "GERADOR" } },
            { "spw_title",    new[]{ "Generadores", "Spawners", "生成器", "Спавнеры", "Générateurs", "Geradores" } },
            { "spw_types",    new[]{ "{0} tipo(s)", "{0} type(s)", "{0} 种", "{0} тип(ов)", "{0} type(s)", "{0} tipo(s)" } },
            { "spw_pick_hint",new[]{ "Elegí qué tipo de generador querés colocar.", "Choose which spawner to place.", "选择要放置的生成器类型。", "Выберите тип спавнера.", "Choisissez le type de générateur.", "Escolha que tipo de gerador você quer colocar." } },
            { "spw_slime",    new[]{ "Generador de slimes", "Slime Spawner", "史莱姆生成器", "Спавнер слаймов", "Générateur de slimes", "Gerador de slimes" } },
            { "spw_slime_desc",new[]{ "Genera slimes del juego cada cierto tiempo.", "Spawns the game's slimes periodically.", "定期生成游戏中的史莱姆。", "Периодически создаёт слаймов.", "Fait apparaître des slimes régulièrement.", "Gera slimes do jogo de tempos em tempos." } },
            { "spw_hen",      new[]{ "Generador de gallinas", "Chicken Spawner", "小鸡生成器", "Спавнер куриц", "Générateur de poules", "Gerador de galinhas" } },
            { "spw_hen_desc", new[]{ "Genera gallinas y pollitos del juego.", "Spawns the game's hens and chicks.", "生成游戏中的母鸡和小鸡。", "Создаёт куриц и цыплят.", "Fait apparaître poules et poussins.", "Gera galinhas e pintinhos do jogo." } },
            { "spw_freq",     new[]{ "Cada cuánto aparecen", "How often they appear", "生成间隔", "Как часто появляются", "Fréquence d'apparition", "De quanto em quanto aparecem" } },
            { "spw_unit_sec", new[]{ "Segundos", "Seconds", "秒", "Секунды", "Secondes", "Segundos" } },
            { "spw_unit_min", new[]{ "Minutos", "Minutes", "分钟", "Минуты", "Minutes", "Minutos" } },
            { "spw_freq_hint",new[]{ "Tiempo real: 10 segundos o varios minutos, como quieras.", "Real time: 10 seconds or several minutes, your call.", "真实时间：10 秒或几分钟，随你设置。", "Реальное время: 10 секунд или несколько минут.", "Temps réel : 10 secondes ou plusieurs minutes.", "Tempo real: 10 segundos ou vários minutos." } },
            { "spw_max",      new[]{ "Máximo en la zona", "Max in the area", "区域上限", "Максимум в зоне", "Maximum dans la zone", "Máximo na área" } },
            { "spw_radius",   new[]{ "Radio de aparición", "Spawn radius", "生成半径", "Радиус спавна", "Rayon d'apparition", "Raio de aparição" } },
            { "spw_refill",   new[]{ "Si no queda ninguno, aparecer al toque", "If none are left, spawn immediately", "如果一个都不剩，立即生成", "Если никого не осталось — спавнить сразу", "S'il n'en reste aucun, générer aussitôt", "Se não sobrar nenhum, aparecer na hora" } },
            { "spw_which",    new[]{ "Qué aparece", "What it spawns", "生成内容", "Что создаёт", "Ce qu'il génère", "O que aparece" } },
            { "spw_place",    new[]{ "Aceptar y colocar", "Accept and place", "确认并放置", "Принять и поставить", "Valider et placer", "Aceitar e colocar" } },
            { "spw_pick_one", new[]{ "Elegí al menos uno", "Pick at least one", "至少选择一个", "Выберите хотя бы одного", "Choisissez-en au moins un", "Escolha pelo menos um" } },
            { "spw_back",     new[]{ "Volver", "Back", "返回", "Назад", "Retour", "Voltar" } },
            { "spw_manage",   new[]{ "Generadores colocados", "Placed spawners", "已放置的生成器", "Размещённые спавнеры", "Générateurs placés", "Geradores colocados" } },
            { "spw_none",     new[]{ "Todavía no colocaste ningún generador.", "You haven't placed any spawner yet.", "你还没有放置任何生成器。", "Вы ещё не разместили спавнеры.", "Aucun générateur placé.", "Você ainda não colocou nenhum gerador." } },
            { "spw_alive",    new[]{ "vivos", "alive", "存活", "живых", "vivants", "vivos" } },
            { "spw_next", new[] { "Próximo", "Next", "下次", "Следующий", "Prochain", "Próximo" } },
            { "spw_now", new[] { "ya", "now", "即将", "сейчас", "maintenant", "já" } },
            { "spw_edit_hint", new[]{ "[E]  Editar este generador", "[E]  Edit this spawner", "[E] 编辑此生成器", "[E]  Изменить этот спавнер", "[E]  Modifier ce générateur", "[E]  Editar este gerador" } },
            { "spw_edit",     new[]{ "Editar", "Edit", "编辑", "Изменить", "Modifier", "Editar" } },
            { "spw_save",     new[]{ "Guardar cambios", "Save changes", "保存更改", "Сохранить", "Enregistrer", "Salvar alterações" } },
            { "spw_del",      new[]{ "Borrar", "Delete", "删除", "Удалить", "Suppr.", "Apagar" } },
            { "spw_radiant",  new[]{ "Modo radiante", "Radiant mode", "辐光模式", "Радиантный режим", "Mode radiant", "Modo radiante" } },
            { "cfg_harvest_hour", new[]{ "Hora de cosecha de los jardines", "Garden harvest hour", "花园收获时间", "Час сбора урожая", "Heure de récolte des jardins", "Hora da colheita dos jardins" } },
            { "cfg_diag",     new[]{ "Diagnósticos en el log (más lento al cargar)", "Diagnostics in the log (slower loading)", "日志诊断（加载更慢）", "Диагностика в логе (медленнее загрузка)", "Diagnostics dans le journal (chargement plus lent)", "Diagnósticos no log (deixa a carga mais lenta)" } },
            { "cfg_snap_dots", new[] { "Puntos de encaje", "Snap dots", "吸附点", "Точки привязки", "Points d'accroche", "Pontos de encaixe" } },
            { "cfg_snap_dots_tip", new[] { "Los circulos amarillos en los bordes. Apagarlos no desactiva el encaje, solo el dibujo.", "The yellow rings on the edges. Turning them off hides the drawing, not the snapping.", "边缘上的黄圈。关闭仅隐藏显示，不影响吸附。", "Жёлтые кружки на краях. Отключает только отрисовку.", "Les cercles jaunes sur les bords. Les masquer ne désactive pas l'accroche.", "Os círculos amarelos nas bordas. Desligar esconde só o desenho, não o encaixe." } },
            { "spw_clear",    new[]{ "Quitar criaturas del mod", "Remove mod creatures", "移除模组生成的生物", "Убрать существ мода", "Retirer les créatures du mod", "Remover criaturas do mod" } },
            { "spw_clear_confirm", new[]{ "¿Seguro? Click de nuevo para quitarlas", "Sure? Click again to remove them", "确定？再次点击以移除", "Уверены? Нажмите ещё раз", "Sûr ? Cliquez encore pour retirer", "Tem certeza? Clique de novo para removê-las" } },
            { "spw_visible",  new[]{ "Spawners visibles", "Show spawners", "显示生成器", "Показывать спавнеры", "Générateurs visibles", "Spawners visíveis" } },
            { "spw_largo",    new[]{ "Largo", "Largo", "巨型史莱姆", "Ларго", "Largo", "Largo" } },
            { "spw_largo_with", new[]{ "Mezclado con", "Mixed with", "混合对象", "Смешан с", "Mélangé avec", "Misturado com" } },
            { "spw_pick_partner", new[]{ "Elegí con qué slime se mezcla", "Pick which slime it mixes with", "选择与哪个史莱姆混合", "Выберите слайма для смешивания", "Choisissez le slime à mélanger", "Escolha com qual slime se mistura" } },
            { "spw_yes",      new[]{ "sí", "yes", "是", "да", "oui", "sim" } },
            { "spw_no",       new[]{ "no", "no", "否", "нет", "non", "não" } },
            { "spw_launch",   new[]{ "fuerza", "force", "力度", "сила", "force", "força" } },
            { "spw_cursor_free", new[]{ "Cursor libre", "Cursor free", "光标自由", "Курсор свободен", "Curseur libre", "Cursor livre" } },
            { "spw_cursor_lock", new[]{ "Cursor fijo", "Cursor locked", "光标锁定", "Курсор закреплён", "Curseur verrouillé", "Cursor fixo" } },
            { "spw_gz_move",  new[]{ "[1] Mover", "[1] Move", "[1] 移动", "[1] Двигать", "[1] Déplacer", "[1] Mover" } },
            { "spw_gz_rot",   new[]{ "[2] Rotar", "[2] Rotate", "[2] 旋转", "[2] Вращать", "[2] Pivoter", "[2] Girar" } },
            { "spw_hud1",     new[]{ "Click izquierdo: colocar  ·  Click derecho / Esc: cancelar",
                                     "Left click: place  ·  Right click / Esc: cancel",
                                     "左键：放置 · 右键/Esc：取消",
                                     "ЛКМ: поставить · ПКМ/Esc: отмена",
                                     "Clic gauche : placer · Clic droit / Échap : annuler", "Clique esquerdo: colocar  ·  Clique direito / Esc: cancelar" } },
            { "spw_hud_rot",  new[]{ "Arrastrá con el click para girar  ·  ENTER: colocar  ·  Click derecho / Esc: cancelar",
                                     "Drag with the click to turn  ·  ENTER: place  ·  Right click / Esc: cancel",
                                     "按住拖动以旋转 · ENTER：放置 · 右键/Esc：取消",
                                     "Тяните с зажатой ЛКМ, чтобы повернуть · ENTER: поставить · ПКМ/Esc: отмена",
                                     "Glissez en cliquant pour pivoter · ENTRÉE : placer · Clic droit / Échap : annuler", "Arraste com o clique para girar  ·  ENTER: colocar  ·  Clique direito / Esc: cancelar" } },
            { "spw_hud2",     new[]{ "En [2] Rotar: rueda gira · Shift+rueda cambia la fuerza · Q/E giran suave",
                                     "In [2] Rotate: wheel turns · Shift+wheel changes force · Q/E turn slowly",
                                     "在[2]旋转中：滚轮转向 · Shift+滚轮改变力度 · Q/E 缓慢转动",
                                     "В [2] Вращать: колесо — поворот · Shift+колесо — сила · Q/E — плавно",
                                     "En [2] Pivoter : molette tourne · Maj+molette change la force · Q/E lentement", "Em [2] Girar: roda gira · Shift+roda muda a força · Q/E giram devagar" } },

            // ── Ctrl+Z ──
            { "undo_done",    new[]{ "Deshecho", "Undone", "已撤销", "Отменено", "Annulé", "Desfeito" } },
            { "undo_empty",   new[]{ "Nada que deshacer", "Nothing to undo", "没有可撤销的操作", "Нечего отменять", "Rien à annuler", "Nada para desfazer" } },
            { "redo_done",    new[]{ "Rehecho", "Redone", "已重做", "Повторено", "Refait", "Refeito" } },
            { "redo_empty",   new[]{ "Nada que rehacer", "Nothing to redo", "没有可重做的操作", "Нечего повторять", "Rien à refaire", "Nada para refazer" } },
            { "undo_subtract", new[]{ "restar", "subtract", "减去", "вычитание", "soustraction", "subtrair" } },
            { "st_subtract", new[]{ "Restar", "Subtract", "减去", "Вычесть", "Soustraire", "Subtrair" } },
            { "st_subtract_box", new[]{ "Caja", "Box", "方块", "Куб", "Boîte", "Caixa" } },
            { "st_subtract_cyl", new[]{ "Cilindro", "Cylinder", "圆柱", "Цилиндр", "Cylindre", "Cilindro" } },
            { "subtract_hint", new[]{ "Restar: Enter aplica a la selección. Rueda = tamaño. RMB cancela.", "Subtract: Enter applies to selection. Scroll = size. RMB cancels.", "减去：Enter应用到选区。滚轮调大小。右键取消。", "Вычитание: Enter по выделению. Колесо = размер. ПКМ отмена.", "Soustraire : Entrée sur la sélection. Molette = taille. Clic droit annule.", "Subtrair: Enter na seleção. Scroll = tamanho. RMB cancela." } },
            { "subtract_need_sel", new[]{ "Seleccioná piezas para restar", "Select pieces to subtract", "请选择要减去的物体", "Выделите объекты", "Sélectionnez des pièces", "Selecione peças" } },
            { "subtract_fail", new[]{ "No se pudo restar (malla ilegible)", "Subtract failed (unreadable mesh)", "减去失败（网格不可读）", "Не удалось вычесть", "Échec soustraction", "Falha ao subtrair" } },
            { "subtract_ok", new[]{ "Restado: {0} mallas", "Subtracted: {0} meshes", "已减去：{0} 网格", "Вычтено: {0}", "Soustrait : {0}", "Subtraído: {0}" } },
            { "zone_solids", new[]{ "Sólidos", "Solids", "实体", "Тела", "Solides", "Sólidos" } },
            { "solid_sphere", new[]{ "Esfera", "Sphere", "球", "Сфера", "Sphère", "Esfera" } },
            { "solid_negative", new[]{ "Marcar negativa", "Toggle negative", "切换负体", "Вычитаемое тело", "Activer le négatif", "Marcar negativa" } },
            { "solid_apply", new[]{ "Unir / cortar", "Union / cut", "合并 / 切割", "Объединить / вырезать", "Unir / couper", "Unir / cortar" } },
            { "solid_work", new[]{ "Calculando…", "Working…", "计算中…", "Вычисление…", "Calcul…", "Calculando…" } },
            { "solid_selection", new[]{ "Seleccionadas / negativas", "Selected / negative", "选中 / 负体", "Выбрано / отрицательных", "Sélection / négatifs", "Selecionadas / negativas" } },
            { "solid_help", new[]{ "Ctrl + clic para seleccionar varias piezas.", "Ctrl + click to select multiple parts.", "Ctrl + 点击可多选。", "Ctrl + щелчок для выбора нескольких деталей.", "Ctrl + clic pour sélectionner plusieurs pièces.", "Ctrl + clique para selecionar várias peças." } },
            { "st_vegetables", new[]{ "Vegetales", "Vegetables", "蔬菜", "Овощи", "Légumes", "Vegetais" } },
            { "scbcat_Vegetales de suelo", new[]{ "Vegetales", "Vegetables", "蔬菜", "Овощи", "Légumes", "Vegetais" } },
            { "zone_consumables", new[]{ "Consumibles para slime", "Slime food growers", "消耗品", "Расходники", "Consommables", "Consumíveis" } },
            { "undo_place",   new[]{ "colocar", "place", "放置", "размещение", "placement", "colocar" } },
            { "undo_delete",  new[]{ "borrar", "delete", "删除", "удаление", "suppression", "apagar" } },
            { "undo_move",    new[]{ "mover", "move", "移动", "перемещение", "déplacement", "mover" } },
            { "undo_dup",     new[]{ "duplicar", "duplicate", "复制", "дублирование", "dupliquer", "duplicar" } },
            { "undo_spawner", new[]{ "colocar spawner", "place spawner", "放置生成器", "размещение спавнера", "placer générateur", "colocar spawner" } },
            { "undo_draw",    new[]{ "dibujar", "draw", "绘制", "рисование", "dessin", "desenhar" } },
            { "undo_wipe",    new[]{ "borrar todos los dibujos", "erase all drawings", "清除所有绘制", "стереть все рисунки", "effacer tous les dessins", "apagar todos os desenhos" } },
            { "st_continuous", new[]{ "CONTINUO", "CONTINUOUS", "连续", "НЕПРЕРЫВНО", "CONTINU", "CONTÍNUO" } },
            { "st_delete",     new[]{ "BORRAR", "DELETE", "删除", "УДАЛИТЬ", "SUPPRIMER", "APAGAR" } },
            { "st_freecam",    new[]{ "CÁM. LIBRE", "FREE CAM", "自由视角", "СВОБ. КАМЕРА", "CAM. LIBRE", "CÂM. LIVRE" } },
            { "st_cursor_locked", new[]{ "MIRA", "AIM", "瞄准", "ПРИЦЕЛ", "VISÉE", "MIRA" } },
            { "st_cursor_free",   new[]{ "PUNTERO", "CURSOR", "光标", "КУРСОР", "CURSEUR", "PONTEIRO" } },
            { "st_snap",       new[]{ "IMÁN", "SNAP", "吸附", "ПРИТЯЖ.", "AIMANT", "ÍMÃ" } },
            { "st_exit_btn",   new[]{ "Salir", "Exit", "退出", "Выход", "Quitter", "Sair" } },
            { "st_rmb",        new[]{ "Click der", "RMB", "右键", "ПКМ", "Clic droit", "Clique dir." } },
            { "st_unavailable", new[]{ "Cargando el modelo… si tarda, espera un segundo y volvé a clickear.",
                                       "Loading the model… if it lags, wait a second and click again.",
                                       "正在加载模型…若稍慢，等一秒再点。",
                                       "Загрузка модели… если зависает, подожди секунду и нажми снова.",
                                       "Chargement du modèle… si ça tarde, attends une seconde et reclique.",
                                       "Carregando o modelo… se demorar, espere um segundo e clique de novo." } },
            { "st_loading", new[]{ "Cargando el modelo del catálogo… no hace falta visitar la zona ni guardarlo.",
                                   "Loading the catalog model… no need to visit the zone or save it.",
                                   "正在从目录加载模型…无需前往区域或保存。",
                                   "Загрузка модели из каталога… зону посещать и сохранять не нужно.",
                                   "Chargement du modèle du catalogue… pas besoin de visiter la zone ni de l’enregistrer.",
                                   "Carregando o modelo do catálogo… não precisa visitar a zona nem salvar." } },
            { "st_search_ph",  new[]{ "Buscar modelo…", "Search model…", "搜索模型…", "Поиск модели…", "Rechercher…", "Buscar modelo…" } },
            { "st_filter_all", new[]{ "Todos", "All", "全部", "Все", "Tous", "Todos" } },
            { "st_recent",     new[]{ "Recientes", "Recent", "最近", "Недавние", "Récents", "Recentes" } },
            { "sbt_selection_count", new[]{ "{0} seleccionados   [1] Mover   [2] Rotar   [3] Libre   [4] Escala", "{0} selected   [1] Move   [2] Rotate   [3] Free   [4] Scale", "{0} 个已选   [1] 移动   [2] 旋转   [3] 自由   [4] 缩放", "Выбрано {0}   [1] Перемещение   [2] Вращение   [3] Свободно   [4] Масштаб", "{0} sélectionnés   [1] Déplacer   [2] Pivoter   [3] Libre   [4] Échelle", "{0} selecionados   [1] Mover   [2] Girar   [3] Livre   [4] Escala" } },
            { "sbt_selection_hint", new[]{ "Ctrl+clic suma o quita · Ctrl+D duplica · RMB mira · Esc cierra", "Ctrl+click adds or removes · Ctrl+D duplicates · RMB looks · Esc exits", "Ctrl+单击增减选择 · Ctrl+D 复制 · 按住右键环视 · Esc 退出", "Ctrl+щелчок меняет выбор · Ctrl+D копирует · ПКМ обзор · Esc выход", "Ctrl+clic ajoute ou retire · Ctrl+D duplique · Clic droit pour regarder · Échap ferme", "Ctrl+clique adiciona ou remove · Ctrl+D duplica · Botão direito para olhar · Esc sai" } },
            { "st_info_sel",   new[]{ "Seleccionado", "Selected", "已选", "Выбрано", "Sélectionné", "Selecionado" } },
            { "st_info_line",  new[]{ "Escala {0} · {1} · Imán {2}", "Scale {0} · {1} · Snap {2}", "缩放 {0} · {1} · 吸附 {2}", "Масштаб {0} · {1} · Притяж. {2}", "Échelle {0} · {1} · Aimant {2}", "Escala {0} · {1} · Ímã {2}" } },
            { "st_hint_place", new[]{
                "[Click] colocar · Ctrl+D · [1/2/3/4] gizmos · T alinear superficie · Q/Z girar · RMB hold = mira",
                "[Click] place · Ctrl+D · [1/2/3/4] gizmos · T align surface · Q/Z rotate · hold RMB = look",
                "[左键]放置 · [右键]取消 · 滚轮缩放 · 方向键高度 · Q/Z旋转",
                "[ЛКМ] ставить · [ПКМ] сбросить · колесо масштаб · стрелки высота · Q/Z поворот",
                "[Clic G] placer · [Clic D] lâcher · molette échelle · flèches hauteur · Q/Z pivoter", "[Clique esq.] colocar · [Clique dir.] soltar · roda escala · setas altura · Q/Z girar" } },
            { "st_hint_browse", new[]{
                "Click selecciona · Ctrl+click suma · Ctrl+D duplica · [1/2/3/4] gizmos · [E] borrar (sin colocar) · RMB hold mira",
                "Click selects · Ctrl+click adds · Ctrl+D duplicates · [1/2/3/4] gizmos · [E] delete (not while placing) · hold RMB look",
                "选择模型(光标转为瞄准) · WASD飞行 · [E]删除 · [R]光标 · [右键]退出",
                "Выберите модель (курсор → прицел) · WASD полёт · [E] удалить · [R] курсор · [ПКМ] выход",
                "Choisissez un modèle (curseur → visée) · WASD voler · [E] supprimer · [R] curseur · [Clic D] sortir", "Escolha um modelo (o cursor vira mira) · WASD voa · [E] apagar · [R] cursor · [Clique dir.] sair" } },

            // ── Nombres de las ZONAS REALES del juego (unifican las sub-zonas internas) ──
            { "scb_zones", new[]{ "Zonas", "Zones", "区域", "Зоны", "Zones", "Zonas" } },
            { "liquid_plane", new[]{ "Plano", "Plane", "平面", "Плоскость", "Plan", "Plano" } },
            { "liquid_box", new[]{ "Caja", "Box", "方盒", "Блок", "Bloc", "Caixa" } },
            { "liquid_cylinder", new[]{ "Cilindro", "Cylinder", "圆柱", "Цилиндр", "Cylindre", "Cilindro" } },
            { "liquid_sphere", new[]{ "Esfera", "Sphere", "球体", "Сфера", "Sphère", "Esfera" } },
            { "liquid_scale", new[]{ "Tecla 4 · Arrastrá un eje para estirar el líquido", "4 · Drag an axis to stretch the liquid", "4 · 拖动轴缩放液体", "4 · Потяните ось для изменения размера", "4 · Étirer le liquide sur un axe", "4 · Arraste um eixo para esticar o líquido" } },
            { "zone_all", new[]{ "Todas las zonas", "All zones", "全部区域", "Все зоны", "Toutes les zones", "Todas as zonas" } },
            { "zone_conservatory", new[]{ "El Conservatorio", "The Conservatory", "温室", "Оранжерея", "Le Conservatoire", "O Conservatório" } },
            { "zone_fields",       new[]{ "Campos Arcoíris", "Rainbow Fields", "彩虹田野", "Радужные поля", "Champs Arc-en-ciel", "Campos Arco-Íris" } },
            { "zone_ember",        new[]{ "Valle Ember", "Ember Valley", "余烬谷", "Тлеющая долина", "Vallée des Braises", "Vale Ember" } },
            { "zone_starlight",    new[]{ "Costa Estelar", "Starlight Strand", "星光海岸", "Звёздный берег", "Rivage Étoilé", "Costa Estelar" } },
            { "zone_loading", new[]{ "Cargando catálogo…", "Loading catalog…", "正在加载目录…", "Загрузка каталога…", "Chargement du catalogue…", "Carregando catálogo…" } },
            { "zone_bluffs",       new[]{ "Nevados (Powderfall Bluffs)", "Powderfall Bluffs", "落雪崖", "Снежные утёсы", "Falaises Enneigées", "Penhascos Nevados" } },
            { "zone_labyrinth",    new[]{ "El Laberinto Gris", "The Grey Labyrinth", "灰色迷宫", "Серый лабиринт", "Le Labyrinthe Gris", "O Labirinto Cinzento" } },
            { "zone_dreamland",    new[]{ "Tierra de Sueños", "Dream Land", "梦境之地", "Страна снов", "Pays des Rêves", "Terra dos Sonhos" } },
            { "zone_transitions",  new[]{ "Transiciones", "Transitions", "过渡区", "Переходы", "Transitions", "Transições" } },
            { "scb_fav_zone",   new[]{ "Favoritos", "Favorites", "收藏", "Избранное", "Favoris", "Favoritos" } },
            { "scb_fav_empty",  new[]{ "Todavía no marcaste favoritos. Tocá el cuadradito de una tarjeta para dejar un corazón.", "No favorites yet. Tap the little square on a card to leave a heart.", "还没有收藏。点击卡片上的小方块留下一个爱心。", "Пока нет избранного. Нажмите квадратик на карточке, чтобы поставить сердечко.", "Aucun favori. Touchez le petit carré d'une carte pour laisser un cœur.", "Você ainda não marcou favoritos. Toque no quadradinho de um card para deixar um coração." } },
            { "scb_save_tip", new[]{
                "Se guardan copias de los modelos cargados para el catálogo. Tus construcciones se guardan automáticamente. Modelos en disco: {0}.",
                "This saves copies of loaded models for the catalog. Your builds save automatically. Models on disk: {0}.",
                "此操作将已加载模型的副本保存到目录。你的建造会自动保存。磁盘中的模型：{0}。",
                "В каталог сохраняются копии загруженных моделей. Ваши постройки сохраняются автоматически. Моделей на диске: {0}.",
                "Des copies des modèles chargés sont enregistrées pour le catalogue. Vos constructions sont sauvegardées automatiquement. Modèles sur disque : {0}.",
                "Cópias dos modelos carregados são salvas para o catálogo. Suas construções são salvas automaticamente. Modelos no disco: {0}." } },
            { "scb_builds",   new[]{ "Construido en tu rancho: {0}", "Built in your ranch: {0}", "已在牧场建造：{0}", "Построено на ранчо: {0}", "Construit dans ton ranch : {0}", "Construído no seu rancho: {0}" } },
            // Tutorial inicial (todas las funciones; modal con "No volver a mostrar")
            { "scb_tut_title", new[]{ "Guía de Custom Ranch Builder", "Custom Ranch Builder guide", "Custom Ranch Builder 指南", "Гид Custom Ranch Builder", "Guide Custom Ranch Builder", "Guia Custom Ranch Builder" } },
            { "scb_tut_page",  new[]{ "{0}/{1}", "{0}/{1}", "{0}/{1}", "{0}/{1}", "{0}/{1}", "{0}/{1}" } },
            { "scb_tut_p1",    new[]{
                "F5 abre este menú (o el atajo que hayas puesto en Config). Arriba están las pestañas: Parcelas, Prefabs, Estructuras, Escena, Libre, Música, Comunidad y Config. Este tutorial cubre todo; el ? de Escena y el botón en Config lo vuelven a abrir.",
                "F5 opens this menu (or the bind you set in Config). Tabs: Plots, Prefabs, Structures, Scene, Free, Music, Community and Config. This tutorial covers all of them; Scene’s ? and Config can reopen it.",
                "F5 打开本菜单（或你在设置里改的快捷键）。标签：地块、预制、结构、场景、自由、音乐、社区、设置。本教程覆盖全部；场景的 ? 和设置可再次打开。",
                "F5 открывает меню (или ваша клавиша в настройках). Вкладки: участки, префабы, строения, сцена, свободно, музыка, сообщество, настройки. Обучение покрывает всё; ? на Сцене и кнопка в Config открывают снова.",
                "F5 ouvre ce menu (ou le raccourci de Config). Onglets : parcelles, prefabs, structures, scene, libre, musique, communaute, config. Ce tutoriel couvre tout ; le ? de Scene et Config le rouvrent.",
                "F5 abre este menu (ou o atalho em Config). Abas: parcelas, prefabs, estruturas, cena, livre, musica, comunidade e config. Este tutorial cobre tudo; o ? de Cena e Config reabrem." } },
            { "scb_tut_p2",    new[]{
                "PARCELAS: comprá un corral, jardín, silo, gallinero o estanque y colocalo con click. La rueda gira; Shift acerca. Las mejoras se compran mirando la parcela (como en el juego). En Config, modo creativo = todo gratis. Los jardines custom se plantan tirando la semilla al plot.",
                "PLOTS: buy a corral, garden, silo, coop or pond and click to place. Scroll rotates; Shift nudges. Buy upgrades by looking at the plot (vanilla UI). Config → Creative = free. Custom gardens plant when you shoot the seed onto the plot.",
                "地块：购买围栏、花园、筒仓、鸡舍或池塘后点击放置。滚轮旋转；Shift 微调。看着地块买升级（原版 UI）。设置里的创造模式免费。自定义花园把种子射到地上即可种植。",
                "УЧАСТКИ: купите загон, сад, силос, курятник или пруд и кликните для установки. Колесо крутит; Shift сдвигает. Улучшения — как в ванили, глядя на участок. Творческий режим в Config = бесплатно. Семена сада сажаются выстрелом в плот.",
                "PARCELLES : achetez corral, jardin, silo, poulailler ou etang et cliquez pour poser. Molette = rotation ; Shift = ajuster. Les upgrades s'achètent en visant la parcelle. Mode creatif = gratuit. Les jardins custom se plantent en tirant la graine.",
                "PARCELAS: compre curral, jardim, silo, galinheiro ou lago e clique para colocar. Roda gira; Shift ajusta. Melhorias olhando a parcela (UI vanilla). Criativo em Config = gratis. Jardins custom plantam atirando a semente no plot." } },
            { "scb_tut_p3",    new[]{
                "PREFABS = casas y ranchos listos. ESTRUCTURAS = paredes, pisos y props del menú propio. ESCENA es el mundo de verdad: rocas, acantilados, árboles y vallas. COMUNIDAD copia zonas enteras (dos esquinas) con spawners.",
                "PREFABS = ready-made houses and ranches. STRUCTURES = walls, floors and menu props. SCENE is the real world: rocks, cliffs, trees and fences. COMMUNITY copies whole zones (two corners) including spawners.",
                "预制 = 现成房屋/牧场。结构 = 菜单里的墙、地板和道具。场景才是真实世界：从游戏区域复制的岩石、悬崖、树和围栏。社区中心稍后推出。",
                "ПРЕФАБЫ = готовые дома. СТРОЕНИЯ = стены и полы меню. СЦЕНА — настоящий мир: скалы, утёсы, деревья и заборы из зон игры. Community Hub позже.",
                "PREFABS = maisons toutes faites. STRUCTURES = murs et props du menu. SCENE = le vrai monde : rochers, falaises, arbres et barrieres copies des zones. Community Hub plus tard.",
                "PREFABS = casas prontas. ESTRUTURAS = paredes e props do menu. CENA e o mundo de verdade: rochas, penhascos, arvores e cercas copiados das zonas. Community Hub depois." } },
            { "scb_tut_p4",    new[]{
                "ESCENA — catálogo: todos los modelos detectados se pueden colocar YA, sin visitar la zona ni pulsar Guardar. Si el fantasma tarda un segundo, esperá: está cargando la geometría.",
                "SCENE — catalog: every detected model can be placed NOW, without visiting the zone or pressing Save. If the ghost takes a second, wait: geometry is loading.",
                "场景目录：前往区域并点「保存已加载模型」。它使用游戏此刻内存中的模型，不是列表里选中的区域。多走走，让悬崖和地面也进来，不只是小石头。",
                "СЦЕНА — каталог: зайдите в зону и нажмите «Сохранить загруженные». Берётся то, что сейчас в памяти, не выбранная в списке зона. Пройдитесь, чтобы попали утёсы и полы, не только мелкие камни.",
                "SCENE — catalogue : allez dans une zone et « Sauver les modeles charges ». Ca prend ce qui est en memoire MAINTENANT, pas la zone cochee. Marchez pour capturer falaises et sols, pas seulement les petits rochers.",
                "CENA — catalogo: va a uma zona e «Salvar modelos carregados». Usa o que o jogo tem na memoria AGORA, nao a zona da lista. Ande a area para entrar penhascos e pisos, nao so pedras pequenas." } },
            { "scb_tut_p5",    new[]{
                "Las copias se guardan en segundo plano: podés seguir jugando. Lo que colocás en el rancho se guarda solo. Expansions guarda el mapa y sus spawners en una DLL en Mods. Marcá dos esquinas para capturarlo.",
                "Copies save in the background — keep playing. Ranch placements save on their own. Expansions saves the map and its spawners as a DLL in Mods. Mark two corners to capture it.",
                "副本在后台保存，可继续玩。牧场上的放置会单独自动保存。软上限约 900 件，硬上限 1800，以免存档损坏。",
                "Копии пишутся в фоне — играйте дальше. Постройки ранчо сохраняются отдельно. Мягкий лимит ~900, жёсткий 1800, чтобы сейв не сломался.",
                "Les copies s'enregistrent en arriere-plan. Ce que vous posez au ranch se sauvegarde tout seul. Plafond souple ~900, dur 1800, pour ne pas casser la save.",
                "As copias salvam em segundo plano. O que voce coloca no rancho salva sozinho. Teto brando ~900, duro 1800, para nao quebrar o save." } },
            { "scb_tut_p6",    new[]{
                "Colocar en Escena: click en una tarjeta, aparece el fantasma, click izquierdo coloca. Rueda gira, Shift escala. R entra a editar un modelo ya puesto. El cartel [R] al mirar gadgets está oculto por defecto: mantené E para verlo; R sigue editando. Los modelos de escena no muestran ese cartel.",
                "Placing in Scene: click a card, ghost appears, left-click places. Scroll rotates, Shift scales. R edits a placed model. The [R] popup on gadgets is hidden by default: hold E to peek; R still edits. Scene models never show that popup.",
                "场景放置：点卡片出现幽灵，左键放下。滚轮旋转，Shift 缩放。R 编辑已放置模型。看向装置时的 [R] 默认隐藏：按住 E 查看；R 仍可编辑。场景模型不显示该提示。",
                "Ставить в Сцене: клик по карточке — призрак, ЛКМ ставит. Колесо крутит, Shift масштаб. R правит уже поставленное. Подсказка [R] на гаджетах скрыта: удерживайте E; R всё равно редактирует. Модели сцены её не показывают.",
                "Poser en Scene : clic sur une carte, fantome, clic gauche pose. Molette = rotation, Shift = echelle. R edite un modele pose. L'infobulle [R] des gadgets est masquee : maintenez E ; R edite encore. Les modeles de scene ne l'affichent pas.",
                "Colocar em Cena: clique no card, fantasma, botao esquerdo poe. Roda gira, Shift escala. R edita modelo posto. O aviso [R] nos gadgets fica oculto: segure E; R ainda edita. Modelos de cena nao mostram isso." } },
            { "scb_tut_p7",    new[]{
                "SPAWNERS: hay un menú propio para soltar slimes, gallinas y recursos. Los radiantes siguen radiantes al aspirarlos y al dispararlos. En Config podés mostrar u ocultar los marcadores del mundo.",
                "SPAWNERS: a dedicated menu drops slimes, chickens and resources. Radiants stay radiant in the vac and when you shoot them. Config can show or hide world markers.",
                "生成器：独立菜单可放置史莱姆、鸡和资源。光辉个体吸入背包和射出后仍保持光辉。设置里可显示/隐藏世界标记。",
                "СПАВНЕРЫ: отдельное меню для слаймов, кур и ресурсов. Радиант остаётся радиантом в вакууме и при выстреле. В Config можно спрятать маркеры.",
                "SPAWNERS : un menu dedie pose slimes, poules et ressources. Les radiants restent radiants dans le vac et au tir. Config affiche ou cache les marqueurs.",
                "SPAWNERS: menu proprio para slimes, galinhas e recursos. Radiantes continuam radiantes no vac e ao atirar. Config mostra ou esconde marcadores." } },
            { "scb_tut_p8",    new[]{
                "MÚSICA: cambiá lo que suena en cada zona, elegí pistas del juego o archivos tuyos. «Aplicar ahora» fuerza el cambio en la zona actual. Comunidad es el Hub para compartir ranchos — todavía próximamente.",
                "MUSIC: change what plays in each zone, pick game tracks or your own files. “Apply now” forces the current zone. Community is the Hub to share ranches — still coming soon.",
                "音乐：可改每个区域的曲子，选游戏曲目或自己的文件。「立即应用」强制当前区域。社区是分享牧场的中心——仍即将推出。",
                "МУЗЫКА: меняйте трек зоны, берите игровые или свои файлы. «Применить» форсирует текущую зону. Сообщество — хаб обмена ранчо, пока скоро.",
                "MUSIQUE : changez la zone, pistes du jeu ou vos fichiers. « Appliquer » force la zone actuelle. Communaute = Hub pour partager — encore bientot.",
                "MUSICA: mude o que toca em cada zona, faixas do jogo ou seus arquivos. «Aplicar agora» forca a zona atual. Comunidade e o Hub para partilhar — ainda em breve." } },
            { "scb_tut_p9",    new[]{
                "CONFIG: idioma, interfaz clásica (la vieja, borde rosa), creativo, rendimiento (Equilibrado / Modesto / Rápido), streaming de piezas lejanas, ocultar parcelas vanilla y preparar save para sacar el mod. Ocultar cartel [R] está ON por defecto.",
                "CONFIG: language, classic UI (the old pink-border look), creative, performance (Balanced / Modest / Fast), streaming distant pieces, hide vanilla plots, and vanilla-save prep. Hide [R] popup is ON by default.",
                "设置：语言、经典界面（旧粉边）、创造、性能（均衡/省/快）、远距流式加载、隐藏原版地块、原版存档准备。默认隐藏 [R] 提示。",
                "CONFIG: язык, классический UI (розовая рамка), творческий, производительность, стриминг дальних кусков, скрыть ванильные участки, подготовка ванильного сейва. Скрытие [R] включено по умолчанию.",
                "CONFIG : langue, UI classique (ancienne bordure rose), creatif, perf, streaming des pieces lointaines, cacher les parcelles vanilla, prep save vanilla. Masquer [R] est ON par defaut.",
                "CONFIG: idioma, UI classica (borda rosa antiga), criativo, desempenho, streaming de pecas longe, ocultar parcelas vanilla e preparar save vanilla. Ocultar [R] vem ligado." } },
            { "scb_tut_p10",   new[]{
                "GUARDADO: cuando el juego guarda, el mod guarda con él (parcelas, silos, jardines, escena) en Documentos/SlimeRancher2. En Config hay backup, exportar e importar packs. No fuerces miles de piezas de escena: el tope existe para no corromper el slot.",
                "SAVING: when the game saves, the mod saves with it (plots, silos, gardens, scene) under Documents/SlimeRancher2. Config has backup, export and import packs. Don’t force thousands of scene pieces — the cap exists so the slot doesn’t corrupt.",
                "保存：游戏存档时模组一起存（地块、筒仓、花园、场景）到 Documents/SlimeRancher2。设置里有备份、导出和导入包。不要硬堆海量场景件——上限是为了避免槽位损坏。",
                "СЕЙВ: когда игра пишет, мод пишет вместе (участки, силосы, сады, сцена) в Documents/SlimeRancher2. В Config — бэкап, экспорт и импорт. Не ставьте тысячи кусков — лимит спасает слот.",
                "SAVE : quand le jeu sauve, le mod sauve (parcelles, silos, jardins, scene) dans Documents/SlimeRancher2. Config : backup, export, import. N'empilez pas des milliers de pieces — le plafond protege le slot.",
                "SAVE: quando o jogo salva, o mod salva (parcelas, silos, jardins, cena) em Documents/SlimeRancher2. Config tem backup, exportar e importar. Nao empilhe milhares de pecas — o teto protege o slot." } },
            { "scb_tut_p11",   new[]{
                "LIBRE (Free Build) es legado: bloques y trazos, no el terreno de SR2. Queda avisado y las herramientas arrancan ocultas. Para acantilados, suelos y vallas de santuario usá ESCENA. Las vallas/barreras de santuario se colocan con colisión para contener slimes.",
                "FREE BUILD is legacy: blocks and strokes, not SR2 terrain. It stays warned and the tools start hidden. For cliffs, floors and sanctuary fences use SCENE. Sanctuary barriers place with collision so they can hold slimes.",
                "自由建造是旧版：方块和笔触，不是 SR2 地形。会持续警告，工具默认隐藏。悬崖、地面和圣所围栏请用场景。圣所屏障带碰撞，可拦住史莱姆。",
                "FREE BUILD устарел: блоки, не ландшафт SR2. Предупреждение всегда, инструменты скрыты. Утёсы, полы и заборы святилища — СЦЕНА. Барьеры ставятся с коллизией, чтобы держать слаймов.",
                "LIBRE est legacy : blocs, pas le terrain SR2. L'avertissement reste, outils caches. Falaises, sols et barrieres de sanctuaire = SCENE. Les barrieres ont une collision pour contenir les slimes.",
                "LIVRE e legado: blocos, nao o terreno de SR2. O aviso fica, ferramentas comecam ocultas. Penhascos, pisos e cercas do santuario: CENA. Barreiras nascem com colisao para conter slimes." } },
            { "scb_tut_p12",   new[]{
                "Si al teleport o al volver al rancho un jardín o silo queda vacío, reentrá al plot: el mod recablea y restaura. Recolector elder del gallinero deluxe se registra de nuevo al comprar la mejora. Si una textura se rompe: visitá esa zona y «Actualizar texturas». Listo — a construir.",
                "If a garden or silo is empty after a teleport, look at the plot again: the mod rewires and restores. The deluxe-coop elder collector re-registers when you buy the upgrade. Broken textures: visit that zone and “Refresh textures”. That’s it — go build.",
                "传送或回牧场后若花园/筒仓变空，再看一眼地块：模组会重接并恢复。豪华鸡舍的 elder 收集器在购买升级后会重新注册。纹理坏了：进入该区域并「刷新纹理」。可以开始建造了。",
                "Если после телепорта сад или силос пуст — посмотрите на участок: мод переподключит и восстановит. Elder-сборщик deluxe-курятника регистрируется после покупки апгрейда. Сломанные текстуры: зайдите в зону и «Обновить текстуры». Можно строить.",
                "Si jardin ou silo est vide apres un teleport, visez la parcelle : le mod recable et restaure. Le collecteur elder du poulailler deluxe se re-enregistre a l'achat. Textures cassees : allez dans la zone et « Rafraichir textures ». A vous de construire.",
                "Se jardim ou silo ficar vazio apos teleport, olhe o plot: o mod religa e restaura. O coletor elder do galinheiro deluxe registra de novo na compra. Textura quebrada: visite a zona e «Atualizar texturas». Agora e so construir." } },
            { "scb_tut_next",  new[]{ "Siguiente ►", "Next ►", "下一页 ►", "Далее ►", "Suivant ►", "Próximo ►" } },
            { "scb_tut_prev",  new[]{ "◄ Anterior", "◄ Back", "◄ 上一页", "◄ Назад", "◄ Retour", "◄ Anterior" } },
            { "scb_tut_close", new[]{ "Entendido", "Got it", "明白了", "Понятно", "Compris", "Entendi" } },
            { "scb_tut_hide",  new[]{ "No volver a mostrar", "Don't show again", "不再显示", "Больше не показывать", "Ne plus afficher", "Não mostrar de novo" } },
            // Carga forzada de zonas lejanas (obsoleto: SR2 no expone esas escenas por nombre)
            { "scb_offline_btn",   new[]{ "Preparar catálogo completo (desde archivos)", "Prepare full catalog (from game files)", "从游戏文件准备完整目录", "Полный каталог из файлов игры", "Preparer catalogue complet (fichiers)", "Preparar catalogo completo (arquivos)" } },
            { "scb_offline_tip",   new[]{ "Lee los bundles de TODAS las zonas sin teletransportarte ni cargar el mapa. Las zonas grandes nunca caben enteras en memoria: por eso se leen los archivos.", "Reads bundles for ALL zones without teleporting or loading the map. Large zones never fit fully in memory — that is why files are read.", "读取全部区域的资源包，无需传送或加载地图。大区域无法完整进内存，因此读取文件。", "Читает бандлы ВСЕХ зон без телепорта и загрузки карты. Большие зоны не помещаются в память целиком.", "Lit les bundles de TOUTES les zones sans teleport ni chargement carte. Les grandes zones ne tiennent jamais en memoire.", "Le bundles de TODAS as zonas sem teleportar nem carregar o mapa. Zonas grandes nunca cabem inteiras na memoria." } },
            { "scb_far_btn",       new[]{ "Cargar zonas lejanas (legado)", "Load distant zones (legacy)", "加载远处区域（旧）", "Загрузить дальние зоны (старое)", "Charger zones lointaines (legacy)", "Carregar zonas distantes (legado)" } },
            { "scb_far_tip",       new[]{ "LEGADO: intenta LoadScene de zonas. No cubre celdas no streameadas. Preferí Preparar catálogo completo.", "LEGACY: tries LoadScene on zones. Misses unloaded cells. Prefer Prepare full catalog.", "旧方式：LoadScene。无法覆盖未加载单元格。请优先完整目录。", "УСТАРЕЛО: LoadScene. Не покрывает незагруженные ячейки.", "LEGACY: LoadScene. Ne couvre pas les cellules non streamees.", "LEGADO: LoadScene. Nao cobre celulas nao carregadas. Prefira o catalogo completo." } },
            { "scb_far_running",   new[]{ "Cargando zonas lejanas… {0}/{1}", "Loading distant zones… {0}/{1}", "正在加载远处区域… {0}/{1}", "Загрузка дальних зон… {0}/{1}", "Chargement des zones lointaines… {0}/{1}", "Carregando zonas distantes… {0}/{1}" } },
            { "scb_far_none",      new[]{ "No hay zonas lejanas por cargar (ya están todas).", "No distant zones to load (all already loaded).", "没有要加载的远处区域（已全部加载）。", "Нет дальних зон для загрузки (все уже загружены).", "Aucune zone lointaine à charger (toutes déjà chargées).", "Não há zonas distantes para carregar (já estão todas)." } },
            { "scb_far_loading",   new[]{ "Cargando {0}/{1}: {2}", "Loading {0}/{1}: {2}", "加载中 {0}/{1}：{2}", "Загрузка {0}/{1}: {2}", "Chargement {0}/{1} : {2}", "Carregando {0}/{1}: {2}" } },
            { "scb_far_scanning",  new[]{ "Escaneando {0}/{1}: {2}", "Scanning {0}/{1}: {2}", "扫描中 {0}/{1}：{2}", "Сканирование {0}/{1}: {2}", "Analyse {0}/{1} : {2}", "Escaneando {0}/{1}: {2}" } },
            { "scb_far_unloading", new[]{ "Descargando {0}/{1}: {2}", "Unloading {0}/{1}: {2}", "卸载中 {0}/{1}：{2}", "Выгрузка {0}/{1}: {2}", "Déchargement {0}/{1} : {2}", "Descarregando {0}/{1}: {2}" } },
            { "scb_far_done",      new[]{ "Listo: {0} zonas escaneadas · {1} modelos en total.", "Done: {0} zones scanned · {1} models total.", "完成：已扫描 {0} 个区域 · 共 {1} 个模型。", "Готово: просканировано {0} зон · всего {1} моделей.", "Terminé : {0} zones analysées · {1} modèles au total.", "Pronto: {0} zonas escaneadas · {1} modelos no total." } },
            // Categorías de SceneBuilder (display)
            // Subcategorías nuevas (catálogo en 2 niveles) + los 6 grupos grandes
            { "scbcat_Montanas",    new[]{ "Montañas", "Mountains", "山脉", "Горы", "Montagnes", "Montanhas" } },
            { "scbcat_Acantilados", new[]{ "Acantilados", "Cliffs", "峭壁", "Утёсы", "Falaises", "Penhascos" } },
            { "scbcat_Arena",       new[]{ "Arena", "Sand", "沙地", "Песок", "Sable", "Areia" } },
            { "scbcat_Flores",      new[]{ "Flores", "Flowers", "花朵", "Цветы", "Fleurs", "Flores" } },
            { "scbcat_Pasto",       new[]{ "Pasto", "Grass", "草地", "Трава", "Herbe", "Grama" } },
            { "scbcat_Musgo",       new[]{ "Musgo", "Moss", "苔藓", "Мох", "Mousse", "Musgo" } },
            { "scbcat_Enredaderas", new[]{ "Enredaderas", "Vines", "藤蔓", "Лианы", "Lianes", "Trepadeiras" } },
            { "scbcat_Coral",       new[]{ "Coral y algas", "Coral & kelp", "珊瑚与海藻", "Кораллы", "Corail & algues", "Coral e algas" } },
            { "scbcat_Arbustos",    new[]{ "Arbustos", "Bushes", "灌木", "Кусты", "Buissons", "Arbustos" } },
            { "scbcat_Cristales",   new[]{ "Cristales", "Crystals", "水晶", "Кристаллы", "Cristaux", "Cristais" } },
            { "scbcat_Rocas grandes", new[]{ "Rocas grandes", "Boulders", "巨石", "Валуны", "Rochers", "Rochas grandes" } },
            { "scbcat_Muros",       new[]{ "Muros", "Walls", "墙壁", "Стены", "Murs", "Muros" } },
            { "scbcat_Puentes",     new[]{ "Puentes", "Bridges", "桥梁", "Мосты", "Ponts", "Pontes" } },
            { "scbcat_Puertas",     new[]{ "Puertas", "Doors", "门", "Двери", "Portes", "Portas" } },
            { "scbcat_Escaleras",   new[]{ "Escaleras", "Stairs", "楼梯", "Лестницы", "Escaliers", "Escadas" } },
            { "scbcat_Plataformas", new[]{ "Plataformas", "Platforms", "平台", "Платформы", "Plateformes", "Plataformas" } },
            { "scbcat_Techos",      new[]{ "Techos", "Roofs", "屋顶", "Крыши", "Toits", "Telhados" } },
            { "scbcat_Pilares",     new[]{ "Pilares", "Pillars", "柱子", "Колонны", "Piliers", "Pilares" } },
            { "scbcat_Edificios",   new[]{ "Edificios", "Buildings", "建筑", "Здания", "Bâtiments", "Prédios" } },
            { "scbcat_Tuberias",    new[]{ "Tuberías", "Pipes", "管道", "Трубы", "Tuyaux", "Tubulações" } },
            { "scbcat_Estatuas",    new[]{ "Estatuas", "Statues", "雕像", "Статуи", "Statues", "Estátuas" } },
            { "scbcat_Reliquias",   new[]{ "Reliquias", "Relics", "遗物", "Реликвии", "Reliques", "Relíquias" } },
            { "scbgrp_Terreno",     new[]{ "Terreno", "Terrain", "地形", "Ландшафт", "Terrain", "Terreno" } },
            { "scbgrp_Vegetacion",  new[]{ "Vegetación", "Vegetation", "植被", "Растительность", "Végétation", "Vegetação" } },
            { "scbgrp_Rocas",       new[]{ "Rocas", "Rocks", "岩石", "Камни", "Roches", "Rochas" } },
            { "scbgrp_Estructuras", new[]{ "Estructuras", "Structures", "建筑结构", "Постройки", "Structures", "Estruturas" } },
            { "scbgrp_Ruinas",      new[]{ "Ruinas", "Ruins", "遗迹", "Руины", "Ruines", "Ruínas" } },
            { "scbgrp_Decoracion",  new[]{ "Decoración", "Decoration", "装饰", "Декор", "Décoration", "Decoração" } },
            { "scbcat_Suelos",      new[]{ "Suelos", "Floors", "地面", "Полы", "Sols", "Pisos" } },
            { "scbcat_Caminos",     new[]{ "Caminos", "Paths", "道路", "Дорожки", "Chemins", "Caminhos" } },
            { "scbcat_Piedras",     new[]{ "Piedras", "Rocks", "岩石", "Камни", "Roches", "Pedras" } },
            { "scbcat_Cuevas",      new[]{ "Cuevas", "Caves", "洞穴", "Пещеры", "Grottes", "Cavernas" } },
            { "scbcat_Arcos",       new[]{ "Arcos", "Arches", "拱门", "Арки", "Arches", "Arcos" } },
            { "scbcat_Estructuras", new[]{ "Estructuras", "Structures", "结构", "Постройки", "Structures", "Estruturas" } },
            { "scbcat_Ruinas",      new[]{ "Ruinas", "Ruins", "遗迹", "Руины", "Ruines", "Ruínas" } },
            { "scbcat_Arboles",     new[]{ "Árboles", "Trees", "树木", "Деревья", "Arbres", "Árvores" } },
            { "scbcat_Vegetacion",  new[]{ "Vegetación", "Vegetation", "植被", "Растения", "Végétation", "Vegetação" } },
            { "scbcat_Hongos",      new[]{ "Hongos", "Mushrooms", "蘑菇", "Грибы", "Champignons", "Cogumelos" } },
            { "scbcat_Vallas",      new[]{ "Vallas", "Fences", "栅栏", "Заборы", "Clôtures", "Cercas" } },
            { "scbcat_Luces",       new[]{ "Luces", "Lights", "灯", "Огни", "Lumières", "Luzes" } },
            { "scbcat_Agua",        new[]{ "Agua", "Water", "水", "Вода", "Eau", "Água" } },
            { "scbcat_Props",       new[]{ "Props", "Props", "道具", "Объекты", "Props", "Props" } },
            { "hdr_your_builds", new[]{ "TUS CONSTRUCCIONES", "YOUR BUILDS", "你的建筑", "ВАШИ ПОСТРОЙКИ", "VOS CONSTRUCTIONS", "SUAS CONSTRUÇÕES" } },
            { "hdr_your_plots",  new[]{ "TUS PARCELAS", "YOUR PLACES", "你的地块", "ВАШИ УЧАСТКИ", "VOS PARCELLES", "SUAS PARCELAS" } },
            { "no_builds_yet",   new[]{ "Nada construido todavía.", "Nothing built yet.", "尚未建造任何东西。", "Пока ничего не построено.", "Rien construit pour l'instant.", "Nada construído ainda." } },
            { "no_plots_yet",    new[]{ "No hay parcelas todavía. ¡Compra una arriba!", "No places yet! Buy one above.", "尚无地块。请在上面购买！", "Пока нет участков. Купите выше!", "Pas encore de parcelles. Achetez-en une ci-dessus !", "Ainda não há parcelas. Compre uma acima!" } },
            { "btn_close",       new[]{ "Cerrar (F5)", "Close (F5)", "关闭 (F5)", "Закрыть (F5)", "Fermer (F5)", "Fechar (F5)" } },
            { "no_items_cat",    new[]{ "(sin items en esta categoría)", "(no items in this category)", "（此类别中无物品）", "(нет предметов в этой категории)", "(aucun article dans cette catégorie)", "(sem itens nesta categoria)" } },
            { "tool_remove",     new[]{ "MODO QUITAR", "REMOVE MODE", "移除模式", "РЕЖИМ УДАЛЕНИЯ", "MODE RETIRER", "MODO REMOVER" } },
            { "tool_remove_hint", new[]{
                "Click IZQ = Romper lo que mires     ·     F9 / Click DER / Esc = Salir",
                "L-Click = Break what you aim at     ·     F9 / R-Click / Esc = Exit",
                "左键 = 打碎目标     ·     F9 / 右键 / Esc = 退出",
                "ЛКМ = Сломать цель     ·     F9 / ПКМ / Esc = Выход",
                "Clic G = Casser la cible     ·     F9 / Clic D / Esc = Quitter", "Clique ESQ = Quebrar o que você olhar     ·     F9 / Clique DIR / Esc = Sair" } },
            { "tip_paint", new[]{
                "Apuntá a una estructura y click izq. Q = material · E = color · R = Pintar/Textura.",
                "Aim at a structure and left-click. Q = material · E = color · R = Paint/Texture.",
                "瞄准结构并左键单击。Q = 材质 · E = 颜色 · R = 上色/纹理。",
                "Наведите на строение и ЛКМ. Q = материал · E = цвет · R = Цвет/Текстура.",
                "Visez une structure et clic gauche. Q = matériau · E = couleur · R = Peindre/Texture.", "Mire numa estrutura e clique esq. Q = material · E = cor · R = Pintar/Textura." } },
            { "tip_floor", new[]{
                "Elegí 2 esquinas con la mira; el costo sube con el área (1x1 ≈ 25 NB).",
                "Choose 2 corners with your aim; cost depends on area (1x1 ≈ 25 NB).",
                "用瞄准选择两个角；成本取决于面积（1x1 ≈ 25 NB）。",
                "Выберите 2 угла прицелом; стоимость зависит от площади (1x1 ≈ 25 NB).",
                "Choisissez 2 coins avec votre visée ; le coût dépend de la surface (1x1 ≈ 25 NB).", "Escolha 2 cantos com a mira; o custo sobe com a área (1x1 ≈ 25 NB)." } },
            { "tip_freedraw", new[]{
                "Mantené CLICK IZQ y barré sobre la superficie: deja un trazo plano pegado. Material = el del PaintTool (F7).",
                "Hold L-CLICK and sweep on a surface: leaves a flat stroke. Material = PaintTool's (F7).",
                "按住左键并在表面上滑动：留下平面笔触。材质 = PaintTool 的 (F7)。",
                "Удерживайте ЛКМ и ведите по поверхности: остаётся плоский штрих. Материал = PaintTool (F7).",
                "Maintenez le clic G et balayez sur une surface : laisse un trait plat. Matériau = PaintTool (F7).", "Segure o CLIQUE ESQ e arraste sobre a superfície: deixa um traço plano colado. Material = o do PaintTool (F7)." } },
            { "tip_polygon", new[]{
                "Click puntos para contornear cualquier forma, ENTER para rellenar. Material = el del PaintTool.",
                "Click points to outline any shape, ENTER to fill it. Material = PaintTool's.",
                "点击点勾勒任意形状，按 ENTER 填充。材质 = PaintTool 的。",
                "Нажимайте точки для контура любой формы, ENTER для заливки. Материал = PaintTool.",
                "Cliquez pour tracer n'importe quelle forme, ENTER pour la remplir. Matériau = PaintTool.", "Clique pontos para contornar qualquer forma e ENTER para preencher. Material = o do PaintTool." } },
            { "tip_remove", new[]{
                "Apuntá a una estructura/suelo/plot y click para romperlo. Esc/click der = salir.",
                "Aim at a structure/floor/plot and click to break it. Esc/R-Click = exit.",
                "瞄准结构/地板/地块并单击以打碎。Esc/右键 = 退出。",
                "Наведите на строение/пол/участок и нажмите, чтобы сломать. Esc/ПКМ = выход.",
                "Visez une structure/sol/parcelle et cliquez pour la casser. Esc/Clic D = quitter.", "Mire numa estrutura/piso/parcela e clique para quebrar. Esc/clique dir. = sair." } },

            // ---- GADGET EDITOR HUD ----
            { "gadget_air",     new[]{ "AIRE", "AIR", "空中", "ВОЗДУХ", "AIR", "AR" } },
            { "gadget_ground",  new[]{ "SUELO", "GROUND", "地面", "ЗЕМЛЯ", "SOL", "CHÃO" } },
            { "gadget_freecam_on", new[]{ " [F] FreeCam activa", " [F] FreeCam on", " [F] 自由视角开", " [F] FreeCam вкл", " [F] Caméra libre activée", " [F] Câmera livre ativa" } },
            { "gadget_edit_hud", new[]{
                "[1]Mover [2]Rotar [3]Libre [+/-]Esc [Inicio]Reset [F]FreeCam [H]{0}{1} [R]OK [Der]Cancel",
                "[1]Move [2]Rotate [3]Free [+/-]Scale [Home]Reset [F]FreeCam [H]{0}{1} [R]OK [R-C]Cancel",
                "[1]移动 [2]旋转 [3]自由 [+/-]缩放 [Home]重置 [F]自由 [H]{0}{1} [R]确定 [右]取消",
                "[1]Двиг [2]Вращ [3]Своб [+/-]Разм [Home]Сброс [F]FreeCam [H]{0}{1} [R]OK [ПКМ]Отм",
                "[1]Dépl [2]Piv [3]Libre [+/-]Taille [Début]Réinit [F]FreeCam [H]{0}{1} [R]OK [D]Ann", "[1]Mover [2]Girar [3]Livre [+/-]Esc [Home]Reset [F]FreeCam [H]{0}{1} [R]OK [Dir]Cancelar" } },
            { "gadget_move_hint", new[]{
                "MOVER: arrastra flechas — Q/E altura",
                "MOVE: drag arrows — Q/E height",
                "移动：拖动箭头 — Q/E 高度",
                "ДВИЖ: тащите стрелки — Q/E высота",
                "DÉPL: glissez flèches — Q/E hauteur", "MOVER: arraste as setas — Q/E altura" } },
            { "gadget_rotate_hint", new[]{
                "ROTAR: arrastra círculos",
                "ROTATE: drag circles",
                "旋转：拖动圆圈",
                "ВРАЩ: тащите круги",
                "PIVOT: glissez cercles", "GIRAR: arraste os círculos" } },
            { "gadget_freehand_hint", new[]{
                "LIBRE: mira posiciona — Q/E altura · H aire",
                "FREE: crosshair places — Q/E height · H air",
                "自由：准星放置 — Q/E 高度 · H 空中",
                "СВОБ: прицел ставит — Q/E высота · H воздух",
                "LIBRE: viseur place — Q/E hauteur · H air", "LIVRE: a mira posiciona — Q/E altura · H ar" } },
            { "gadget_freecam_hud", new[]{
                "CÁM. LIBRE — WASD/Espacio/Ctrl volar · Shift turbo · [F]/[Der] salir",
                "FREE CAM — WASD/Space/Ctrl fly · Shift boost · [F]/[R-C] exit",
                "自由视角 — WASD/Space/Ctrl 飞行 · Shift 加速 · [F]/[右] 退出",
                "СВОБ. КАМЕРА — WASD/Space/Ctrl полёт · Shift ускор · [F]/[ПКМ] выход",
                "CAM. LIBRE — WASD/Espace/Ctrl voler · Shift turbo · [F]/[D] quitter", "CÂM. LIVRE — WASD/Espaço/Ctrl voar · Shift turbo · [F]/[Dir] sair" } },

            // ---- PLACEMENT HUD ----
            { "pos_valid",    new[]{ "VÁLIDA", "VALID", "有效", "ДОПУСТИМО", "VALIDE", "VÁLIDA" } },
            { "size_label", new[] { "Tamaño", "Size", "尺寸", "Размер", "Taille", "Tamanho" } },
            { "grid_label", new[] { "Grilla", "Grid", "网格", "Сетка", "Grille", "Grade" } },
            { "key_click", new[] { "Clic", "Click", "点击", "Клик", "Clic", "Clique" } },
            { "key_esc", new[] { "Esc", "Esc", "Esc", "Esc", "Échap", "Esc" } },
            { "act_place", new[] { "colocar", "place", "放置", "поставить", "placer", "colocar" } },
            { "act_rotate", new[] { "girar", "rotate", "旋转", "повернуть", "tourner", "girar" } },
            { "act_height", new[] { "altura", "height", "高度", "высота", "hauteur", "altura" } },
            { "act_cancel", new[] { "cancelar", "cancel", "取消", "отмена", "annuler", "cancelar" } },
            { "pos_invalid",  new[]{ "INVÁLIDA (obstruida)", "INVALID (blocked)", "无效（被阻挡）", "НЕДОПУСТИМО (заблок.)", "INVALIDE (obstruée)", "INVÁLIDA (obstruída)" } },
            { "placing_hud", new[]{
                "Colocando: {0} — Posición {1}",
                "Placing: {0} — Position {1}",
                "放置：{0} — 位置 {1}",
                "Размещение: {0} — Позиция {1}",
                "Placement : {0} — Position {1}", "Colocando: {0} — Posição {1}" } },
            { "height_hud", new[]{
                "↑/↓ = Subir/Bajar altura ({0}m) · Inicio = Reset",
                "↑/↓ = Raise/Lower height ({0}m) · Home = Reset",
                "↑/↓ = 升高/降低 ({0}m) · Home = 重置",
                "↑/↓ = Выше/Ниже ({0}m) · Home = Сброс",
                "↑/↓ = Monter/Descendre ({0}m) · Début = Réinit", "↑/↓ = Subir/Descer altura ({0}m) · Home = Reset" } },
            { "scale_hud", new[]{
                "[ / ] = Escala (x{0:0.00}) · G = Grilla ({1}) · T = Pegar ({2})",
                "[ / ] = Scale (x{0:0.00}) · G = Grid ({1}) · T = Snap ({2})",
                "[ / ] = 缩放 (x{0:0.00}) · G = 网格 ({1}) · T = 吸附 ({2})",
                "[ / ] = Масштаб (x{0:0.00}) · G = Сетка ({1}) · T = Прилип. ({2})",
                "[ / ] = Échelle (x{0:0.00}) · G = Grille ({1}) · T = Coller ({2})", "[ / ] = Escala (x{0:0.00}) · G = Grade ({1}) · T = Colar ({2})" } },
            { "on_label",     new[]{ "ON", "ON", "开", "ВКЛ", "ON", "ON" } },
            { "off_label",    new[]{ "OFF", "OFF", "关", "ВЫКЛ", "OFF", "OFF" } },

            // ---- FLOOR BUILDER ----
            { "floor_title",  new[]{ "DIBUJAR SUELO", "DRAW FLOOR", "绘制地板", "НАРИСОВАТЬ ПОЛ", "DESSINER SOL", "DESENHAR PISO" } },
            { "floor_pick_a", new[]{ "Elegí la 1ª esquina (click IZQ)", "Choose 1st corner (L-CLICK)", "选择第一个角（左键）", "Выберите 1-й угол (ЛКМ)", "Choisissez 1er coin (Clic G)", "Escolha o 1º canto (clique ESQ)" } },
            { "floor_pick_b", new[]{ "Elegí la 2ª esquina — {0}x{1} = {2} NB", "Choose 2nd corner — {0}x{1} = {2} NB", "选择第二个角 — {0}x{1} = {2} NB", "Выберите 2-й угол — {0}x{1} = {2} NB", "Choisissez 2e coin — {0}x{1} = {2} NB", "Escolha o 2º canto — {0}x{1} = {2} NB" } },
            { "floor_hint",   new[]{ "Click IZQ = fijar esquina · Click DER / Esc = cancelar", "L-CLICK = set corner · R-Click / Esc = cancel", "左键 = 设置角 · 右键 / Esc = 取消", "ЛКМ = угол · ПКМ / Esc = отмена", "Clic G = coin · Clic D / Esc = annuler", "Clique ESQ = fixar canto · Clique DIR / Esc = cancelar" } },

            // ---- FREE DRAW ----
            { "freedraw_erase", new[]{
                "FREE DRAW — BORRAR (E) — Mantené click para borrar parte de una línea (aire también)",
                "FREE DRAW — ERASE (E) — Hold click to erase part of a line (works in air too)",
                "自由绘制 — 擦除 (E) — 按住以擦除线条部分（空中也可）",
                "FREE DRAW — СТИРАНИЕ (E) — Зажмите чтобы стереть часть линии",
                "FREE DRAW — EFFACER (E) — Maintenez pour effacer une partie du trait", "FREE DRAW — APAGAR (E) — Segure o clique para apagar parte de uma linha (no ar também)" } },
            { "freedraw_hud", new[]{
                "{0} · ancho {1}/{2} · Q pincel · C color · [ ] ancho · E borrar",
                "{0} · width {1}/{2} · Q brush · C color · [ ] width · E erase",
                "{0} · 宽度 {1}/{2} · Q 画笔 · C 颜色 · [ ] 宽度 · E 擦除",
                "{0} · ширина {1}/{2} · Q кисть · C цвет · [ ] ширина · E стереть",
                "{0} · largeur {1}/{2} · Q pinceau · C couleur · [ ] largeur · E effacer", "{0} · largura {1}/{2} · Q pincel · C cor · [ ] largura · E apagar" } },
            { "freedraw_exit", new[]{
                "Click IZQ dibujar · Click DER / Esc salir",
                "L-Click draw · R-Click / Esc exit",
                "左键绘制 · 右键 / Esc 退出",
                "ЛКМ рисовать · ПКМ / Esc выход",
                "Clic G dessiner · Clic D / Esc quitter", "Clique ESQ desenha · Clique DIR / Esc sai" } },
            { "brush_ink",    new[]{ "Tinta (3 líneas)", "Ink (3 lines)", "墨水（3 行）", "Чернила (3 линии)", "Encre (3 lignes)", "Tinta (3 linhas)" } },
            { "brush_spray",  new[]{ "Spray (suave)", "Spray (soft)", "喷雾（柔和）", "Спрей (мягкий)", "Spray (doux)", "Spray (suave)" } },
            { "brush_marker", new[]{ "Marcador (grueso)", "Marker (thick)", "记号笔（粗）", "Маркер (толстый)", "Marqueur (épais)", "Marcador (grosso)" } },
            { "brush_chisel", new[]{ "Cincel (fino)", "Chisel (fine)", "凿子（细）", "Стамеска (тонкая)", "Ciseau (fin)", "Cinzel (fino)" } },

            // ---- POLYGON TOOL ----
            { "poly_title", new[]{ "FORMA IRREGULAR — puntos: {0} ({1} NB)", "IRREGULAR SHAPE — points: {0} ({1} NB)", "不规则形状 — 点：{0}（{1} NB）", "НЕПРАВИЛЬНАЯ ФОРМА — точки: {0} ({1} NB)", "FORME IRRÉGULIÈRE — points : {0} ({1} NB)", "FORMA IRREGULAR — pontos: {0} ({1} NB)" } },
            { "poly_hint", new[]{
                "Click IZQ añadir punto · ENTER rellenar · RETROCEDER deshacer · Click DER / Esc cancelar",
                "L-Click add point · ENTER fill · BACKSPACE undo · R-Click / Esc cancel",
                "左键添加点 · ENTER 填充 · BACKSPACE 撤销 · 右键 / Esc 取消",
                "ЛКМ добавить точку · ENTER залить · BACKSPACE отменить · ПКМ / Esc отмена",
                "Clic G ajouter point · ENTER remplir · BACKSPACE annuler · Clic D / Esc annuler", "Clique ESQ adiciona ponto · ENTER preenche · BACKSPACE desfaz · Clique DIR / Esc cancela" } },

            // ---- PURCHASE / EDIT PANELS ----
            { "buy_prefix",   new[]{ "Comprar: {0}", "Buy: {0}", "购买：{0}", "Купить: {0}", "Acheter : {0}", "Comprar: {0}" } },
            { "size_prefix",  new[]{ "Tamaño: {0}", "Size: {0}", "尺寸：{0}", "Размер: {0}", "Taille : {0}", "Tamanho: {0}" } },
            { "cost_prefix",  new[]{ "Costo: {0} Newbucks", "Cost: {0} Newbucks", "费用：{0} NB", "Цена: {0} NB", "Coût : {0} NB", "Custo: {0} Newbucks" } },
            { "choose_size",  new[]{ "Elegí Tamaño:", "Choose Size:", "选择尺寸：", "Выберите размер:", "Choisissez taille :", "Escolha o Tamanho:" } },
            { "purchase_btn", new[]{ "COMPRAR — {0} Newbucks", "PURCHASE — {0} Newbucks", "购买 — {0} NB", "КУПИТЬ — {0} NB", "ACHETER — {0} NB", "COMPRAR — {0} Newbucks" } },
            { "back_btn",     new[]{ "◄ Volver", "◄ Back", "◄ 返回", "◄ Назад", "◄ Retour", "◄ Voltar" } },
            { "edit_panel_title", new[]{ "Editar: {0}", "Edit: {0}", "编辑：{0}", "Редактировать: {0}", "Modifier : {0}", "Editar: {0}" } },
            { "level_label",  new[]{ "Nivel: {0}/{1}", "Level: {0}/{1}", "等级：{0}/{1}", "Уровень: {0}/{1}", "Niveau : {0}/{1}", "Nível: {0}/{1}" } },
            { "upgrade_btn",  new[]{ "Mejorar ({0} Newbucks)", "Upgrade ({0} Newbucks)", "升级（{0} NB）", "Улучшить ({0} NB)", "Améliorer ({0} NB)", "Melhorar ({0} Newbucks)" } },
            { "max_level",    new[]{ "¡Nivel Máximo!", "Max Level!", "已满级！", "Макс. уровень!", "Niveau Max !", "Nível Máximo!" } },
            { "move_plot_btn", new[]{ "Mover Parcela", "Move Plot", "移动地块", "Переместить", "Déplacer", "Mover Parcela" } },
            { "delete_plot_btn", new[]{ "Eliminar Parcela", "Delete Plot", "删除地块", "Удалить", "Supprimer", "Remover Parcela" } },

            // ---- MENU TITLE ----
            { "menu_title",   new[]{ "Construcción de Rancho", "Ranch Builder", "牧场建造", "Стройка ранчо", "Constructeur de Ranch", "Construção de Rancho" } },
            { "menu_subtitle", new[]{ "Parcelas · Casas · Estructuras", "Plots · Houses · Structures", "地块 · 房屋 · 结构", "Участки · Дома · Строения", "Parcelles · Maisons · Structures", "Parcelas · Casas · Estruturas" } },

            // ---- FREE BUILD TAB ----
            { "free_grid_scale", new[]{
                "G = grilla · [ / ] = escala · ↑/↓ = altura · Rueda/R = rotar",
                "G = grid · [ / ] = scale · ↑/↓ = height · Wheel/R = rotate",
                "G = 网格 · [ / ] = 缩放 · ↑/↓ = 高度 · 滚轮/R = 旋转",
                "G = сетка · [ / ] = масштаб · ↑/↓ = высота · Колёсико/R = поворот",
                "G = grille · [ / ] = échelle · ↑/↓ = hauteur · Molette/R = pivoter", "G = grade · [ / ] = escala · ↑/↓ = altura · Roda/R = girar" } },
            { "delete_build_btn", new[]{ "Borrar", "Delete", "删除", "Удалить", "Supprimer", "Apagar" } },
            { "material_on",  new[]{ "Material: SÍ (Q · E · clic)", "Material: ON (Q · E · click)", "材质：开 (Q · E · 点击)", "Материал: ВКЛ (Q · E · клик)", "Matériau : ON (Q · E · clic)", "Material: LIGADO (Q · E · clique)" } },
            { "nb_abbrev",    new[]{ " NB", " NB", " NB", " NB", " NB", " NB" } },

            // ---- BALANCE / NEWBUCKS ----
            { "newbucks_nogame", new[]{ "Newbucks: (sin partida)", "Newbucks: (no save)", "Newbucks：（无存档）", "Newbucks: (нет игры)", "Newbucks: (aucune partie)", "Newbucks: (sem partida)" } },
            { "newbucks_balance", new[]{ "Newbucks: {0}", "Newbucks: {0}", "NB：{0}", "NB: {0}", "NB : {0}", "Newbucks: {0}" } },

            // ---- TENT HOUSE ----
            { "tent_title",   new[]{ "CARPA", "TENT", "帐篷", "ПАЛАТКА", "TENTE", "BARRACA" } },
            { "tent_hint",    new[]{ "[E] Salir  |  [F] Dormir", "[E] Exit  |  [F] Sleep", "[E] 退出  |  [F] 睡觉", "[E] Выход  |  [F] Спать", "[E] Quitter  |  [F] Dormir", "[E] Sair  |  [F] Dormir" } },

            // ---- COLOR PICKER ----
            { "color_title",  new[]{ "COLOR (rueda RGB)", "COLOR (RGB wheel)", "颜色（RGB 色轮）", "ЦВЕТ (RGB колесо)", "COULEUR (roue RGB)", "COR (roda RGB)" } },
            { "color_brightness", new[]{ "Brillo", "Brightness", "亮度", "Яркость", "Luminosité", "Brilho" } },
            { "color_rgb",    new[]{ "R {0}  G {1}  B {2}", "R {0}  G {1}  B {2}", "R {0}  G {1}  B {2}", "R {0}  G {1}  B {2}", "R {0}  V {1}  B {2}", "R {0}  G {1}  B {2}" } },
            { "color_use",    new[]{ "Usar color", "Use color", "使用颜色", "Использовать", "Utiliser couleur", "Usar cor" } },
            { "color_recent", new[]{ "Recientes", "Recent", "最近使用", "Недавние", "Récents", "Recentes" } },

            // ---- MATERIAL PICKER ----
            { "mat_title",    new[]{ "MATERIAL — escribí para buscar", "MATERIAL — type to search", "材质 — 输入搜索", "МАТЕРИАЛ — введите для поиска", "MATÉRIAU — tapez pour chercher", "MATERIAL — digite para buscar" } },
            { "mat_search_ph", new[]{ "buscar… (Retroceso = borrar)", "search… (Backspace = clear)", "搜索…（退格 = 清除）", "поиск… (Backspace = очистить)", "chercher… (Retro = effacer)", "buscar… (Backspace = apagar)" } },
            { "mat_wood",     new[]{ "Madera", "Wood", "木头", "Дерево", "Bois", "Madeira" } },
            { "mat_dark_wood", new[]{ "Madera Osc.", "Dark Wood", "深色木头", "Тёмное дерево", "Bois foncé", "Madeira Esc." } },
            { "mat_planks",   new[]{ "Tablones", "Planks", "木板", "Доски", "Planches", "Tábuas" } },
            { "mat_stone",    new[]{ "Piedra", "Stone", "石头", "Камень", "Pierre", "Pedra" } },
            { "mat_cobble",   new[]{ "Adoquín", "Cobblestone", "鹅卵石", "Булыжник", "Pavés", "Paralelepípedo" } },
            { "mat_brick",    new[]{ "Ladrillo", "Brick", "砖", "Кирпич", "Brique", "Tijolo" } },
            { "mat_marble",   new[]{ "Mármol", "Marble", "大理石", "Мрамор", "Marbre", "Mármore" } },
            { "mat_concrete", new[]{ "Hormigón", "Concrete", "混凝土", "Бетон", "Béton", "Concreto" } },
            { "mat_sandstone",new[]{ "Arenisca", "Sandstone", "砂岩", "Песчаник", "Grès", "Arenito" } },
            { "mat_slate",    new[]{ "Pizarra", "Slate", "板岩", "Сланец", "Ardoise", "Ardósia" } },
            { "mat_grass",    new[]{ "Césped", "Grass", "草地", "Трава", "Herbe", "Grama" } },
            { "mat_dirt",     new[]{ "Tierra", "Dirt", "泥土", "Земля", "Terre", "Terra" } },
            { "mat_metal",    new[]{ "Metal", "Metal", "金属", "Металл", "Métal", "Metal" } },
            { "mat_gold",     new[]{ "Dorado", "Gold", "金色", "Золото", "Or", "Dourado" } },
            { "mat_rust",     new[]{ "Óxido", "Rust", "锈色", "Ржавчина", "Rouille", "Ferrugem" } },
            { "mat_lava",     new[]{ "Lava", "Lava", "熔岩", "Лава", "Lave", "Lava" } },
        };
    }
}
