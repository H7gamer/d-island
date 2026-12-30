# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""Makes Services/SceneWords.txt: words for things that can be pictured, in every language Wikidata has them in (CC0).
   py tools/scenes/words.py <folder for the downloads>      downloads what's missing there; slowly, as Wikidata asks"""
import collections, json, os, re, sys, time, unicodedata, urllib.parse, urllib.request
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); from objects import OBJECTS, ALSO, NOT_OBJECTS, PHRASES, MINE, ALSO_MINE, INSTEAD, PAPER
FOLDER = sys.argv[1]; OUT = os.path.join(HERE, '..', '..', 'Services', 'SceneWords.txt')
# In the order in which a word that means two of them is taken.
THINGS = {n: 'Q' + q for n, q in (x.split() for x in """sunflower 171497;sunset 166564;sunrise 193294;rainbow 1052;umbrella 41607;lightning 33741;thunder 83301;butterfly 11946202;balloon 183951
airplane 197;candle 12888135;lantern 862454;sea 165;ocean 9430;wave 165848;beach 40080;island 23442;river 4022;lake 23397;boat 35872;ship 11446;rain 7925;storm 81054;snow 7561;winter 1311;ice 23392;moon 405;star 523;night 575
sun 525;sky 527;cloud 8074;mountain 8502;hill 54050;forest 4421;tree 10884;autumn 1314;leaf 33971;spring 1312;summer 1313;flower 506;rose 34687;garden 1107656;field 188869;desert 8514;sand 34679;fire 3196;flame 235544
bird 5113;wing 161358;flight 206021;wind 8094;city 515;street 79007;bridge 12280;road 34442;car 1420;train 870;travel 61509;window 35473;bed 42177;house 3947;home 7743;dance 11639;party 200538;kiss 7307;love 316;heart 1072
crying 152247;tear 76469;dream 36348;sleep 35831;angel 235113;morning 7722;evening 7725;darkness 204170;light 9128;water 283;music 638;song 7366""".replace('\n', ';').split(';'))}
UNSPACED = {'zh', 'ja', 'th', 'lo', 'km', 'my', 'bo', 'wuu', 'yue', 'gan', 'dz', 'shn'}
SAME = {'nb': 'no', 'nn': 'no', 'hr': 'sr', 'bs': 'sr', 'sh': 'sr', 'simple': 'en', 'als': 'de', 'be-tarask': 'be', 'zh-classical': 'zh', 'arz': 'ar', 'fil': 'tl', 'lzh': 'zh'}
# Words that usually mean something else in a song.
NOT = {'hi': 'जान जहान', 'pa': 'ਬਣ بن ਵਚ ਵਚਾਂ وچ وچاں ਮਿੱਤਰ ਮਿੱਤਰਾ ਮਿੱਤਰੋ متر مترا متراں مترو ਅੱਗੇ اگے ਅਰਾਮ ارام ਅੰਗ انگ دل دلاں دلوں دلیں لگی لگیاں پرندہ پرندے ਪਰਿੰਦਾ ਪਰਿੰਦੇ', 'bn': 'না', 'zh': '道 天 日 里 旦 屋 暗 叶 潭 街', 'ja': '日 中 内 市 木 虚 楽 羽 岡 阪 杜 ちょう', 'ta': 'அலகு', 'ko': '해', 'en': 'fall falls falling fell leaves leave light lights lighter lighted lit lighting saw wave waved waving car\'s party\'s wind\'s winds wound winding beds bedded field\'s fielded fielding fielder train\'s training trained trainer book watered watering housed housing housing\'s homer beached beaching shipped shipping shipment rose rise rosy starred starring tree\'d snowed under wings\' angle hearted icing iced ices grounded rosa sol firing fired fires misty floating air match flat ball balls leaved box boxes photo mount mounts clunker clunkers rattletrap rattletraps jalopy jalopies mtn mtns hls frst fls spg spgs gdn gdns fld flds sts brg rds lgt lgts lks riv bch iss',
       'es': 'casa casas ola coche fuego\'s nada vela velas pasa amo llamas llama', 'fr': 'vent été feuille voile vol vole voles', 'de': 'see meer\'s licht weg bank ball reisen kiste kisten mühle mühlen vogel vogels vögel vögeln schleuder schleudern leicht flügel\'s zug zugs', 'it': 'vento\'s vela ora luce', 'pt': 'nada', 'tr': 'kara ara', 'nl': 'maan\'s meer zee\'s weg licht'}
# What nouns alone miss: common verbs and other names. And Hindi, Tamil and Telugu as they're typed in Latin letters.
MORE = {
 'en': 'airplane:flight flights;sea:seaside shore seashore;ocean:oceans;wave:waves tide tides;rain:raining rained rainy rainfall raindrop raindrops downpour;snow:snowing snowy snowflake snowflakes;ice:frozen;moon:moonlight moonlit;star:stars starlight starry;night:nights midnight tonight;sun:sunshine sunlight sunny;sunrise:dawn daybreak;sky:skies;mountain:mountains;forest:woods;autumn:fall-time;leaf:leaf;fire:fires bonfire burning flames;flame:flames;flower:flowers blossom blossoms bloom blooming petals;city:cities downtown skyline town;street:streets sidewalk alley;road:highway roads;car:cars driving drive driver;train:trains railway;travel:journey;flight:fly flying flew;dance:dancing dancer danced dancers dancefloor;party:parties;kiss:kisses kissing kissed;love:loving lover lovers beloved cupid;crying:cry cries cried weep;tear:tears teardrops;dream:dreams dreaming dreamed dreamt daydream daydreams daydreaming dreamland;sleep:sleeping asleep;home:hometown;light:neon;storm:storms stormy;wing:wings;rose:roses;bird:birds;tree:trees',
 'es': 'bed:cama camas;sea:mar mares;wave:olas;rain:lluvia llueve lloviendo llover;moon:luna;night:noche noches anoche;star:estrella estrellas;fire:fuego;love:amor amores;heart:corazón corazones;crying:llorar lloro llora llorando;tear:lágrimas;dance:bailar baila bailando baile bailo;dream:sueño sueños soñar;flight:volar volando;kiss:beso besos besar;sun:sol;sky:cielo;road:camino carretera;travel:viaje;street:calle calles;party:fiesta;sunrise:amanecer;sunset:atardecer;house:casita;home:hogar;wind:viento;flower:flor flores;bird:pájaro pájaros ave aves;tree:árbol árboles',
 'pt': 'rain:chuva chove chovendo chover;night:noite noites;love:amor;heart:coração;crying:chorar chora choro chorando;dance:dançar dança dançando;dream:sonho sonhos sonhar;flight:voar voando;kiss:beijo beijos beijar;party:festa;sea:mar;star:estrela estrelas;sky:céu;road:estrada caminho;bird:pássaro pássaros;tree:árvore árvores',
 'fr': 'rain:pluie pleut pleuvoir;night:nuit nuits minuit;love:amour amours;heart:cœur coeur coeurs;crying:pleurer pleure pleures;dance:danser danse dansez dansons;dream:rêve rêves rêver;flight:envole voler;kiss:baiser baisers;party:fête;wave:vagues vague;star:étoile étoiles;sky:ciel;sun:soleil;summer:été;leaf:feuilles;wind:vents;road:chemin route;bird:oiseau oiseaux;tree:arbre arbres',
 'de': 'rain:regen regnet;night:nacht nächte nachts;love:liebe;heart:herz herzen;crying:weinen weint weine;tear:tränen;dance:tanzen tanz tanzt;dream:traum träume träumen;flight:fliegen fliegt fliege;kiss:kuss küssen;sea:meer meeres;star:sterne stern sternen;sky:himmel;road:straße straßen;fire:feuer;train:züge;bird:vogel vögel vögeln;tree:baum bäume bäumen',
 'it': 'rain:pioggia piove;night:notte notti stanotte;love:amore;heart:cuore cuori;crying:piangere piango piangi;dance:ballare balla ballo;dream:sogno sogni sognare;flight:volare vola volando;kiss:bacio baci baciami;sea:mare;star:stelle stella;sky:cielo;road:strada;bird:uccello uccelli;tree:albero alberi',
 'tr': 'rain:yağmur;night:gece;love:aşk sevda sevgi;heart:kalp kalbim gönül yürek;crying:ağla ağlama ağlıyor;dance:dans;dream:rüya hayal;sea:deniz;star:yıldız;sky:gökyüzü;road:yol;moon:ay mehtap',
 'ru': 'rain:дождь дождя дожди дождем;night:ночь ночи ночью ночей;love:любовь любви люблю;heart:сердце сердца сердцу;crying:плачу плачет плакать плачь;dance:танцуй танцы танцевать танцует;dream:сон мечта мечты сны;flight:летать лечу летит;sea:море моря;star:звезда звезды звезд;sky:небо небеса неба небес;snow:снег снега;tear:слезы;road:дорога дороги;tree:дерево деревья;sun:солнце солнца;bird:птица птицы птиц;tree:деревья деревьев',
 'ar': 'rain:مطر المطر;night:ليل الليل ليله ليلة الليله ليالي;love:حب الحب حبيبي حبيبتي;heart:قلب قلبي القلب;moon:قمر القمر;sea:بحر البحر;star:نجوم نجمه النجوم;sky:سماء السماء السما;sun:شمس الشمس;road:طريق الطريق;crying:بكي ابكي;tear:دموع دمع الدموع;fire:نار النار',
 'hi': 'rain:बारिश बरसात वर्षा बरसे मेघा;night:रात रातें रातों;love:प्यार इश्क़ इश्क मोहब्बत प्रेम;heart:दिल दिलों;crying:रोना रोए रोता;tear:आँसू आंसू;dance:नाच नाचे नाचो;dream:सपना सपने ख्वाब ख़्वाब;flight:उड़ उड़ान;sea:समंदर समुंदर सागर दरिया;star:तारे तारा सितारे;sky:आसमान आसमां गगन अंबर;moon:चाँद चांद चंदा;sun:सूरज;wind:हवा हवाएं;flower:फूल फूलों गुलाब;road:राह रास्ता रास्ते राहें;fire:आग;home:घर;tree:पेड़;cloud:बादल;morning:सुबह;evening:शाम;light:रोशनी',
 'ta': 'rain:மழை;night:இரவு ராத்திரி;love:காதல் காதலி காதலன் அன்பு;heart:இதயம் நெஞ்சம் நெஞ்சு மனசு மனம்;tear:கண்ணீர்;dance:ஆட்டம் நடனம்;dream:கனவு;sea:கடல்;wave:அலை அலைகள்;star:விண்மீன் நட்சத்திரம்;sky:வானம் ஆகாயம் வான்;moon:நிலா நிலவு;sun:சூரியன்;wind:காற்று தென்றல்;flower:பூ மலர் பூக்கள் மலர்கள்;road:பாதை சாலை;fire:தீ நெருப்பு;home:வீடு;tree:மரம்;cloud:மேகம்;morning:காலை;evening:மாலை;river:நதி ஆறு;forest:காடு;mountain:மலை;bird:பறவை;snow:பனி;butterfly:பட்டாம்பூச்சி வண்ணத்துப்பூச்சி;umbrella:குடை;train:ரயில்;boat:படகு ஓடம்',
 'te': 'rain:వర్షం వాన;night:రాత్రి;love:ప్రేమ;heart:గుండె హృదయం మనసు;dream:కల కలలు;sea:సముద్రం కడలి;sky:ఆకాశం;moon:చందమామ జాబిలి వెన్నెల;flower:పువ్వు పూలు;wind:గాలి;star:నక్షత్రం తారలు',
 'ko': 'rain:비 빗속 빗물;night:밤 오늘밤;love:사랑 사랑해;heart:마음 심장;crying:울어 울고;tear:눈물;dance:춤 춤을;dream:꿈;flight:날아 날아가;sea:바다;wave:파도;star:별 별빛;sky:하늘;moon:달 달빛;sun:태양 햇살;wind:바람;flower:꽃 꽃잎;snow:눈꽃 함박눈;road:길;fire:불 불꽃;home:집;tree:나무;cloud:구름;city:도시;street:거리;spring:봄 봄날;winter:겨울;autumn:가을;summer:여름;window:창밖 창문;bird:새들',
 'ja': 'rain:雨;night:夜 今夜 夜空;love:愛 恋;heart:心 胸;tear:涙;crying:泣い 泣く;dance:踊 ダンス;dream:夢;flight:飛べ 飛ぶ 飛んで;sea:海;wave:波;star:星;sky:空;moon:月;sun:太陽;wind:風;flower:花 花びら;blossom:桜;spring:春 桜;snow:雪;road:道;fire:炎 花火;home:家;tree:木;cloud:雲;city:街 都会;light:光;winter:冬;autumn:秋;summer:夏;window:窓;bird:鳥;wing:翼;morning:朝;sunset:夕日 夕焼け;umbrella:傘;train:電車 列車;boat:舟;forest:森;mountain:山;river:川;butterfly:蝶;rainbow:虹;sleep:眠',
 'zh': 'rain:雨 下雨;night:夜 夜晚 夜空 今晚;love:爱 愛 爱情 愛情;heart:心;tear:泪 淚 眼泪 眼淚;crying:哭;dance:跳舞 舞;dream:梦 夢;flight:飞 飛 飞翔 飛翔;sea:海 大海;wave:浪 海浪;star:星 星星 星空;sky:天空;moon:月亮 月光 月;sun:太阳 太陽 阳光 陽光;wind:风 風;flower:花;snow:雪;road:路;fire:火;home:家;tree:树 樹;cloud:云 雲;city:城市;street:街;winter:冬天;autumn:秋天;summer:夏天;spring:春天;window:窗;bird:鸟 鳥;wing:翅膀;umbrella:伞 傘;boat:船;forest:森林;mountain:山;river:河 江;butterfly:蝴蝶;rainbow:彩虹',
 'th': 'rain:ฝน;night:คืน กลางคืน;love:รัก;heart:หัวใจ ใจ;tear:น้ำตา;dream:ฝัน;sea:ทะเล;star:ดาว;sky:ฟ้า ท้องฟ้า;moon:จันทร์ พระจันทร์;sun:ตะวัน พระอาทิตย์;wind:สายลม ลม;flower:ดอกไม้;road:ถนน เส้นทาง;home:บ้าน;rose:กุหลาบ',
 'id': 'rain:hujan;night:malam;love:cinta sayang;heart:hati;crying:menangis tangis;dream:mimpi;sea:laut lautan;star:bintang;sky:langit;moon:bulan;sun:matahari mentari;wind:angin;flower:bunga;road:jalan;home:rumah',
 'vi': 'rain:mưa;night:đêm;love:yêu;sea:biển;sky:trời;moon:trăng;flower:hoa;wind:gió;star:sao;road:đường;home:nhà;cloud:mây;sun:nắng;dream:mơ;tear:lệ',
 # "Not" begins like "house" in Tamil, "time" like an old word for "wind", which is also "leg"; "milk" like "bridge", "to lift" like "sleep". In Malayalam "to end" begins like "shore".
 'ta-none': 'none:இல்ல இல்லை இல்லா கால் காலே கால்கள் காலம் பால் தூக்கு தூக்கி;bridge:பாலத்தில் பாலத்தில;house:இல்லத்தில் இல்லத்தில',
 'ml-none': 'none:തീരാ തീരു തീരില്ല തീരെ പാതാള പാതി',
 'fr-none': 'none:été_là ai_été a_été as_été avons_été avez_été ont_été avait_été;rainbow:arc_en_ciel',
 'pt-none': 'umbrella:guarda_chuva', 'ru-none': 'evening:вечером вечера вечеру;water:воды воде водой', 'tr-none': 'thunder:gök_gürültüsü', 'ur-none': 'darkness:اندھیرا اندھیرے',
 'hi-none': 'none:चाहता चाहती चाहते चाहिए;airplane:हवाई_जहाज', 'pa-none': 'airplane:ਹਵਾਈ_ਜਹਾਜ਼', 'id-none': 'tear:air_mata', 'ko-none': 'none:별로', 'ta-latn-none': 'mountain:malai',
 'vi-none': 'none:vì_sao tại_sao làm_sao sao_em sao_anh không_sao sao_lại sao_phải;sunset:hoàng_hôn;rainbow:cầu_vồng;balloon:bóng_bay;airplane:máy_bay;sun:mặt_trời;tear:nước_mắt',
 'th-none': 'autumn:ฤดูใบไม้ร่วง;spring:ฤดูใบไม้ผลิ;angel:นางฟ้า',
 'zh-none': 'storm:暴风雨 暴風雨;train:火车 火車;none:水平 水果 水准 水準 薪水 香水 风格 風格 风险 風險 风趣 風趣 风度 風度 风光 風光 作风 作風 中心 决心 決心 信心 耐心 粗心 放心 甘心 专心 專心 细心 細心 良心 点心 點心 心理 上海 海报 海報 月份 岁月 歲月 正月 一月 二月 三月 四月 五月 六月 七月 八月 九月 十月 花样 花樣 花招 明星 火气 火氣 天花板 江山 作家 专家 專家 玩家 时光 時光 目光 光荣 光榮 光临 光臨 曝光 花光 知道 味道 道理 开心 開心 小心 心情 关心 關心 担心 擔心 星期 明天 今天 花时间 花費 花费 个月 個月 火车站 光阴 江湖 大家 人家 国家 國家',
 'ja-none': 'balloon:風船;city:町;none:バラバラ 言葉 空気 空っぽ 空間 空虚 空白 空席 空腹 火曜 水曜 月曜 木曜 日曜 今月 来月 先月 毎月 何月 正月 年月 月日 歳月 一月 二月 三月 四月 五月 六月 七月 八月 九月 十月 風邪 風景 風呂 沢山 火傷 花嫁 中心 熱心 無心 感心 関心 決心 初心 用心 水平 歯車 道理 報道 天気 天才 天井 天然 海外 上海 林檎 歌舞伎 波長 電波 光景 観光 愛想 作家 画家 国家 道具 心配 花火大会 光栄 夢中 家族 安心',
 'bn': 'rain:বৃষ্টি;night:রাত রাতে;love:প্রেম ভালোবাসা;heart:হৃদয় মন;sea:সমুদ্র সাগর;river:নদী;moon:চাঁদ;star:তারা;sky:আকাশ;flower:ফুল;wind:বাতাস হাওয়া;dream:স্বপ্ন;road:পথ',
 'ml': 'rain:മഴ;night:രാത്രി;love:പ്രണയം സ്നേഹം;heart:ഹൃദയം മനസ്സ്;sea:കടൽ കടല;river:പുഴ;moon:ചന്ദ്രൻ നിലാവ്;star:നക്ഷത്രം;sky:ആകാശം മാനം;flower:പൂവ്;wind:കാറ്റ്;dream:സ്വപ്നം;road:വഴി',
 'kn': 'rain:ಮಳೆ;night:ರಾತ್ರಿ;love:ಪ್ರೀತಿ ಪ್ರೇಮ;heart:ಹೃದಯ ಮನಸು;sea:ಸಮುದ್ರ ಕಡಲ;moon:ಚಂದ್ರ ಚಂದಿರ;star:ನಕ್ಷತ್ರ;sky:ಆಕಾಶ ಬಾನು;flower:ಹೂವು;wind:ಗಾಳಿ;dream:ಕನಸು',
 'pa': 'rain:ਮੀਂਹ ਬਾਰਿਸ਼;night:ਰਾਤ;love:ਪਿਆਰ ਇਸ਼ਕ;heart:ਦਿਲ;moon:ਚੰਨ ਚੰਦ;star:ਤਾਰੇ;sky:ਅਸਮਾਨ;flower:ਫੁੱਲ',
 'ur': 'rain:بارش برسات;night:رات راتیں;love:محبت عشق پیار;heart:دل;sea:سمندر;moon:چاند;star:ستارے تارے;sky:آسمان;flower:پھول;dream:خواب;wind:ہوا',
 'mr': 'rain:पाऊस पावसात;night:रात्र;love:प्रेम;heart:हृदय मन;sea:समुद्र सागर;moon:चंद्र चांदणे;sky:आकाश;flower:फूल;wind:वारा',
 'he': 'rain:גשם;night:לילה לילות;love:אהבה אוהב;heart:לב לבי;sea:ים;moon:ירח;star:כוכב כוכבים;sky:שמיים שמים;sun:שמש;wind:רוח;flower:פרח פרחים;dream:חלום חלומות;road:דרך;fire:אש;home:בית;dance:לרקוד רוקדת',
 'fa': 'rain:باران بارون;night:شب شبها;love:عشق;heart:دل قلب;sea:دریا;moon:ماه مهتاب;star:ستاره;sky:آسمان آسمون;sun:خورشید;flower:گل;wind:باد;dream:رویا خواب;tear:اشک;home:خانه خونه',
 'pl': 'night:noc nocy;love:miłość kocham;heart:serce;crying:płaczę płakać;dance:tańczyć taniec tańcz;dream:sen sny marzenia;star:gwiazda gwiazdy gwiazd;sky:niebo nieba niebie;sun:słońce',
 'uk': 'night:ніч ночі;love:любов кохання;heart:серце;crying:плачу плакати;dance:танцюй танцювати;dream:сон мрія мрії;star:зірка зірки зорі;sky:небо неба;sun:сонце;tree:дерево',
 'fi': 'rain:sade sataa sateessa;night:yö yöt yössä;love:rakkaus rakastan;heart:sydän sydämeni;crying:itken itkeä;dance:tanssi tanssin tanssia;dream:uni unelma;star:tähti tähdet tähtien;sky:taivas taivaan;moon:kuu;sun:aurinko auringon;sea:meri meren merellä;road:tie',
 'sw': 'rain:mvua;night:usiku;love:upendo mapenzi;heart:moyo;sea:bahari;moon:mwezi;star:nyota;sun:jua;dance:cheza',
 'tl': 'rain:ulan umuulan;night:gabi;love:mahal pag-ibig pagibig;heart:puso;sea:dagat;moon:buwan;star:bituin tala;sky:langit;sun:araw;wind:hangin;flower:bulaklak;dream:panaginip pangarap;crying:umiiyak;tear:luha;home:bahay;dance:sayaw',
 'hi-latn': 'rain:baarish barish barsaat barsat barse megha saawan sawan;night:raat raatein raaton raatan;love:pyaar pyar ishq mohabbat prem ishqa;heart:dil dilon jiya dill;crying:rona roye rota;tear:aansu aansoo;dance:naach nach nacho naache;dream:sapna sapne khwab khwaab khwabon;flight:udd udaan;sea:samundar samandar saagar sagar dariya;wave:lehrein lehar;star:taare tare taara sitare sitaare;sky:aasman aasmaan asmaan gagan ambar aasma;moon:chaand chand chanda;sun:suraj sooraj;wind:hawa hawaein hawayein;flower:phool phoolon;rose:gulab gulaab;road:raah raasta raste raaste raahein;fire:aag;home:ghar;tree:ped;cloud:baadal badal;morning:subah savera;evening:shaam sham;light:roshni;city:shehar sheher shahar;mountain:pahad parbat;river:nadi nadiya;bird:panchi parinda parinde;snow:barf;music:sangeet;song:geet gaana;boat:naiya kashti',
 'ta-latn': 'rain:mazhai mazhaiye mazhaiyil malai;night:iravu iravil raathiri rathiri;love:kaadhal kadhal kadhale kaathal kaadhale anbe anbu kadhali;heart:nenjam nenjil nenje idhayam idhayame manasu manam manasula;tear:kanneer kaneer;dance:aattam;dream:kanavu kanave kanavil;sea:kadal kadalil kadale;wave:alai alaigal alaiye;star:natchathiram vinmeen;sky:vaanam vaaname vaanil vaanathil vaan vanam aagayam;moon:nila nilave nilaa nilavu nilavae;sun:sooriyan suriyan sooriyane;wind:kaatru kaathu kaatre kaatril thendral;flower:poo poove malar malare pookal pookkal poovae;rose:roja;road:paadhai saalai;fire:thee neruppu theeye;home:veedu veetil;tree:maram;cloud:megam megame mega;river:nadhi nadhiye aaru;forest:kaadu;mountain:malaiyil;bird:paravai parava paravaiye;snow:pani paniye;butterfly:pattampoochi vannathupoochi;umbrella:kudai;train:rayil;boat:padagu odam;morning:kaalai;evening:maalai maalaiyil',
}
def get(url, tries=3):
    for i in range(tries):
        try: return json.load(urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'dictionary-builder/1.0'}), timeout=40))
        except Exception as e:
            print('again:', e, flush=True); wait = getattr(e, 'headers', None) and e.headers.get('Retry-After'); time.sleep(min(60, int(wait)) if wait and wait.isdigit() else 5 + 5 * i)
def cached(name, url, pick):
    f = os.path.join(FOLDER, name)
    if not os.path.exists(f):
        if '--offline' in sys.argv: return None
        r = get(url)
        if r is None: return None
        json.dump(pick(r), open(f, 'w', encoding='utf-8'), ensure_ascii=False); time.sleep(1.2)
    return json.load(open(f, encoding='utf-8'))
def normal(w): # the same as SceneWords.Normal
    w = unicodedata.normalize('NFKC', w).lower(); w = re.sub('[\u064b-\u065f\u0670\u0640\u0591-\u05c7\u200c\u200d]', '', w)
    return w.translate(str.maketrans({'’': "'", 'أ': 'ا', 'إ': 'ا', 'آ': 'ا', 'ى': 'ي', 'ё': 'е'}))
def latin(w): return all(ord(c) < 0x250 or 0x1e00 <= ord(c) < 0x1f00 for c in w)
def usable(w, lang):
    if not w or len(w) > 24 or not all(unicodedata.category(c)[0] in 'LM' or c == "'" for c in w): return False
    if lang in UNSPACED: return not latin(w) and (len(w) > 1 or 0x4e00 <= ord(w) < 0xa000) and not (len(w) < 3 and all(0x3040 <= ord(c) < 0x3100 for c in w)) and not (lang in ('th', 'lo', 'km', 'my') and len(w) < 3)
    if lang == 'ko': return 0xac00 <= ord(w[0]) <= 0xd7a3
    return len(w) >= (3 if latin(w) else 2)

# Spoken and changed forms that only count as whole words ("!" in the file): Tamil songs say "kaathu" for wind, but "kaathu" also begins "waited".
WHOLE = {
    'ta': 'sky:விண் விண்ணு விண்ணில் விண்ணில விண்ணுல விண்ணுக்கு விண்ணுக்குள்ள விண்ணோடு விண்ணை வானத்துல;beach:கரையில் கரையில கரையிலே கரையோரம் கரையோர;night:இரவா இரவில் இரவில இரவின் இரவை இரவே இரவும் இரவோடு இரவெல்லாம் ராவுல ராவெல்லாம்;wind:காத்து காத்தா காத்துல காத்தாக காத்தோட காற்றா காற்றாக காற்றில் காற்றில காற்றின் காற்றே காற்றை காற்றோடு;road:வழி வழியில் வழியில வழியிலே வழியெல்லாம் ரோட்டுல;heart:உள்ளம் உள்ளமே உள்ளத்தில் உள்ளத்தில மனசில் மனசில மனசோட மனசே;moon:நிலவே நிலவின் நிலவில் நிலவை நிலவோடு நிலவா நெலா;dream:கனவே கனவில் கனவில கனவின் கனவா கனவோடு கனவெல்லாம் கனா;river:ஆத்துல ஆற்றில் ஆற்றங்கரை;boat:படகில் படகில;home:வீட்டில் வீட்டில வீட்டுல வீட்டுக்கு வீட்டை;forest:காட்டில் காட்டுல காட்டுக்குள்ள;tree:மரத்தில் மரத்துல மரத்தடியில;sun:வெயில் வெயிலு வெயிலில் வெயிலுல;fire:தீயா தீயாய் தீயில் தீயில தீயே நெருப்பா நெருப்பில் நெருப்பே;flower:பூவே பூவா பூவில் பூவின் பூவாய் பூவும் பூவை பூவோடு பூக்கும்;love:அன்பே அன்பில் அன்பின் அன்பா அன்போடு லவ் லவ்வு;sleep:தூக்கம் தூக்கமே தூக்கத்தில் தூக்கத்துல உறக்கம் உறக்கமே;kiss:முத்தம் முத்தமே முத்தங்கள் முத்தத்தில்;light:ஒளி ஒளியே ஒளியில் ஒளியாய் ஒளியும் வெளிச்சம் வெளிச்சமே விளக்கு;song:பாட்டு பாட்டே பாட்டுல பாடல்',
    'ta-latn': 'sky:vinnil vinnukulla vinnukkulla;beach:karaiyil karaiyila;night:iravaa iravile;wind:kaathula kaathaa;road:vazhi vazhiyil vazhiyila;heart:ullam ullame ullathil nenjula nenjukulla manasil;home:veetula;forest:kaatula;sun:veyil;light:velicham oli;kiss:mutham;sleep:thookam urakkam;song:paattu paadal',
}
# Missing from the above when 80 words in 30 languages were written down independently and looked up (December 2026). Words of several parts have a "_"; short ones only count whole.
# Left out because they mean something else as well: "meer" (more), "weg" (away), "kasih" (thanks), "پر" (but), "배" (ship, belly, pear).
CHECKED = {
 'es': 'lightning:relámpago;butterfly:mariposa;balloon:globo;lantern:linterna;ship:buque;sleep:dormir',
 'fr': 'sunrise:aube;lightning:éclair;butterfly:papillon;river:fleuve;storm:orage;sleep:dormir',
 'de': 'balloon:luftballon;storm:gewitter;flower:blume blumen;sleep:schlafen',
 'it': 'sunrise:alba;lightning:lampo;balloon:palloncino;wave:onda onde;forest:bosco;sleep:dormire;morning:mattina;darkness:buio',
 'pt': 'rainbow:arco_íris;lightning:relâmpago;wave:onda ondas;field:campo;sleep:dormir',
 'ru': 'sunrise:рассвет;balloon:шарик;wave:волна волны;beach:берег;storm:гроза;sky:небе;fire:огня;party:праздник;sleep:спать',
 'uk': 'sunrise:світанок;butterfly:метелик;balloon:кулька;wave:хвиля хвилі;beach:берег;storm:гроза;rose:троянда;car:машина;house:будинок хата;party:свято;sleep:спати',
 'pl': 'sunflower:słonecznik;sunrise:świt;lightning:błyskawica;butterfly:motyl;wave:fala fale;boat:łódka;ship:statek;storm:burza;mountain:góry;travel:podróż;party:impreza;tear:łzy;sleep:spać;morning:poranek',
 'nl': 'sunrise:zonsopgang;butterfly:vlinder;balloon:ballon;wave:golven;star:sterren;sky:hemel lucht;cloud:wolken;leaf:bladeren;flower:bloemen;field:veld;flame:vlammen;bird:vogel;wing:vleugels;flight:vliegen;street:straten;window:raam;dance:dansen;tear:tranen;sleep:slapen',
 'sv': 'thunder:åska;wave:våg vågor;sun:sol;rose:ros rosor;flame:lågor;flight:flyga;dance:dansa;crying:gråta gråter;sleep:sova',
 'tr': 'sunset:gün_batımı;sunrise:gün_doğumu;lightning:yıldırım;beach:sahil;river:ırmak;mountain:dağlar;spring:ilkbahar;rose:güller;bird:kuşlar;flight:uçuş;wind:rüzgar;road:yollar;travel:yolculuk;house:ev;home:yuva;love:aşkım;tear:gözyaşları;sleep:uyumak;water:su',
 'hi': 'rainbow:इंद्रधनुष;umbrella:छतरी;lightning:बिजली;balloon:गुब्बारा;airplane:विमान;wave:लहर लहरें लहरों;river:नदिया;boat:कश्ती;ship:जहाज;rain:सावन;storm:तूफान;winter:सर्दी;star:तारों;autumn:पतझड़;spring:बसंत वसंत;summer:गर्मी;garden:बगीचा;field:खेत;desert:रेगिस्तान;wing:पंख;street:गली;bridge:पुल;travel:सफ़र;party:पार्टी;angel:फ़रिश्ता;darkness:अंधेरा अँधेरा;light:उजाला;song:गाना',
 'mr': 'lightning:वीज;balloon:फुगा;candle:मेणबत्ती;lantern:कंदील;wave:लाट लाटा;beach:किनारा;boat:होडी नाव;storm:वादळ;moon:चांद;star:तारे;sky:आभाळ;mountain:डोंगर;forest:जंगल;autumn:शरद;flower:फुले;garden:बाग;field:शेत;flame:ज्योत;wing:पंख;flight:उड्डाण;street:गल्ली;car:गाडी;travel:प्रवास;bed:पलंग;dance:नाच;party:मेजवानी;crying:रडणे;tear:अश्रू;dream:स्वप्न;angel:देवदूत;morning:सकाळ;evening:संध्याकाळ;darkness:अंधार;song:गाणे गाणं',
 'bn': 'thunder:বজ্র;airplane:বিমান;wave:ঢেউ;hill:টিলা;forest:বন;tree:গাছ;flight:উড়ান;road:পথে;home:ঘর;dance:নাচ;party:পার্টি;love:ভালবাসা;angel:দেবদূত;evening:সন্ধ্যা',
 'pa': 'rainbow:ਸਤਰੰਗੀ;lightning:ਬਿਜਲੀ;thunder:ਗਰਜ;lantern:ਲਾਲਟੈਣ;wave:ਲਹਿਰ;beach:ਕਿਨਾਰਾ;river:ਨਦੀ;winter:ਸਰਦੀ;garden:ਬਾਗ;field:ਖੇਤ;flame:ਲਾਟ;wing:ਖੰਭ;street:ਗਲੀ;road:ਰਾਹ;travel:ਸਫ਼ਰ;bed:ਬਿਸਤਰਾ;dance:ਨਾਚ;party:ਪਾਰਟੀ;crying:ਰੋਣਾ;morning:ਸਵੇਰ;evening:ਸ਼ਾਮ;darkness:ਹਨੇਰਾ;light:ਰੌਸ਼ਨੀ',
 'ta': 'sunset:அஸ்தமனம்;sunrise:உதயம்;balloon:பலூன்;airplane:விமானம்;beach:கரை;spring:வசந்தம்;summer:கோடை;flame:சுடர்;wing:சிறகு சிறகுகள்;flight:பறக்க;city:நகரம்;car:கார்;bed:படுக்கை;party:விருந்து;angel:தேவதை;darkness:இருட்டு',
 'te': 'sunflower:పొద్దుతిరుగుడు;rainbow:ఇంద్రధనుస్సు హరివిల్లు;balloon:బెలూన్;wave:అల అలలు కెరటం;beach:తీరం;storm:తుఫాను;star:తార చుక్కలు;night:రేయి;sky:నింగి;cloud:మబ్బు;autumn:శరదృతువు;summer:వేసవి;field:పొలం;fire:నిప్పు;flame:మంట;bird:పిట్ట;road:దారి;travel:ప్రయాణం పయనం;dance:నృత్యం;party:పార్టీ;tear:కన్నీళ్ళు;light:వెలుగు;water:నీళ్ళు',
 'ml': 'sunset:അസ്തമയം;sunrise:ഉദയം;thunder:ഇടി;lake:കായൽ;boat:തോണി;night:രാവ്;cloud:മുകിൽ;mountain:മല;autumn:ശരത്;summer:വേനൽ;flower:പൂക്കൾ;field:പാടം;flight:പറക്കൽ;train:ട്രെയിൻ;window:ജനൽ ജാലകം;party:വിരുന്ന്;love:പ്രേമം;heart:നെഞ്ച്;dream:കനവ് കിനാവ്;evening:സന്ധ്യ;darkness:ഇരുൾ;song:പാട്ട്',
 'kn': 'rainbow:ಕಾಮನಬಿಲ್ಲು;umbrella:ಛತ್ರಿ;balloon:ಬಲೂನ್;candle:ಮೇಣದಬತ್ತಿ;lantern:ಲಾಟೀನು;storm:ಬಿರುಗಾಳಿ;snow:ಮಂಜು;star:ತಾರೆ;night:ಇರುಳು;hill:ಗುಡ್ಡ;spring:ವಸಂತ;flower:ಹೂ;field:ಹೊಲ;street:ಬೀದಿ;road:ದಾರಿ;car:ಕಾರು;travel:ಪಯಣ;bed:ಮಂಚ;kiss:ಮುತ್ತು;love:ಒಲವು;heart:ಎದೆ;crying:ಅಳು;sleep:ನಿದ್ದೆ;angel:ದೇವತೆ;morning:ಬೆಳಗ್ಗೆ ಮುಂಜಾನೆ',
 'ur': 'rainbow:قوس_قزح;lightning:بجلی;balloon:غبارہ;candle:موم_بتی;wave:لہر لہریں;beach:ساحل;river:ندی;boat:ناؤ;storm:طوفان;winter:سردی;star:تارا;summer:گرمی;field:کھیت;bird:پنچھی;wing:پنکھ;flight:اڑان;street:گلی;road:راہ راستہ;car:گاڑی;train:ریل;bed:بستر;dance:ناچ;dream:سپنا;song:گانا',
 'ar': 'rainbow:قوس_قزح;wave:موج موجة أمواج;star:نجمة;cloud:غيوم;flower:زهور;garden:حديقة;field:حقل;bird:عصفور;dance:رقصة;love:حبي;tear:دمعة;dream:أحلام',
 'fa': 'sunflower:آفتابگردان;rainbow:رنگین_کمان;lightning:برق;thunder:رعد;balloon:بادکنک;wave:موج;river:رودخانه;ship:کشتی;star:ستاره\u200cها;sun:آفتاب;flower:گلها;field:دشت;desert:صحرا;sand:شن;street:کوچه;road:جاده;travel:سفر;bed:تخت;party:مهمانی;song:آهنگ',
 'he': 'sunflower:חמנית;rainbow:קשת;lantern:פנס;wave:גל גלים;home:הביתה',
 'el': 'sunflower:ηλιοτρόπιο;sunrise:ανατολή;rainbow:ουράνιο_τόξο;balloon:μπαλόνι;lantern:φανάρι;wave:κύμα κύματα;ship:καράβι;storm:καταιγίδα;rose:τριαντάφυλλο;wing:φτερό φτερά;party:γιορτή;kiss:φιλιά;love:έρωτας;evening:βράδυ',
 'id': 'sunset:senja;sunrise:fajar;lightning:kilat;thunder:guntur;butterfly:kupu_kupu;balloon:balon;airplane:pesawat;wave:gelombang;winter:musim_dingin;autumn:musim_gugur;spring:musim_semi;summer:musim_panas;field:ladang;flame:nyala;bed:kasur;dance:menari;evening:sore;darkness:kegelapan',
 'vi': 'sunrise:bình_minh;lightning:chớp;lantern:đèn_lồng;ocean:đại_dương;wave:sóng;lake:hồ;ship:tàu;winter:mùa_đông;autumn:mùa_thu;leaf:lá;summer:mùa_hè;desert:sa_mạc;wing:cánh;city:thành_phố;street:phố;car:xe;train:tàu_hỏa;travel:du_lịch;window:cửa_sổ;dance:nhảy;angel:thiên_thần;morning:sáng;darkness:bóng_tối;light:ánh_sáng;music:nhạc;song:bài_hát',
 'th': 'rainbow:สายรุ้ง;balloon:ลูกโป่ง;candle:เทียน;wave:คลื่น;field:ทุ่ง;fire:ไฟ;flame:เปลวไฟ;bird:นก;flight:บิน;city:เมือง;car:รถ;dance:เต้นรำ;party:ปาร์ตี้;crying:ร้องไห้;sleep:หลับ;morning:เช้า;darkness:มืด',
 'ja': 'rose:バラ;garden:庭;wing:羽;kiss:キス',
 'ko': 'sunset:노을;sunrise:일출;balloon:풍선;lantern:등불;river:강물;night:밤하늘;field:들판;train:기차;kiss:입맞춤;heart:가슴',
 'zh': 'leaf:落叶;rose:玫瑰;field:田野;train:列车;morning:清晨',
 'hi-latn': 'sunflower:surajmukhi;rainbow:indradhanush;umbrella:chhata;lightning:bijli;butterfly:titli;candle:mombatti;wave:leher;beach:sahil;lake:jheel;boat:naav;storm:toofan toofaan;winter:sardi;star:tara taaron;mountain:pahaad;forest:jungle;autumn:patjhad;leaf:patta;spring:basant;summer:garmi;garden:baagh;field:khet;desert:registan;sand:ret;bird:panchhi;wing:pankh;wind:hawaa hawaon;street:gali galiyan;bridge:pul;road:rasta;car:gaadi;travel:safar;window:khidki;bed:bistar;house:makaan;dance:nachna;love:muhabbat;sleep:neend nindiya;angel:farishta;darkness:andhera;light:ujala;water:paani pani',
 'ta-latn': 'sunflower:sooriyakanthi;rainbow:vaanavil;lightning:minnal minnale;thunder:idi;airplane:vimaanam;lantern:vilakku;beach:karai kadarkarai;island:theevu;lake:yeri;ship:kappal;storm:puyal;cloud:megangal mugil;forest:kaattil;leaf:ilai;spring:vasantham;garden:thottam;desert:paalaivanam;sand:manal;flame:sudar;bird:paravaigal;wing:siragu siragugal;wind:kaatrey;city:nagaram;street:theru veedhi;bridge:paalam;travel:payanam;window:jannal;bed:kattil;house:veettil;dance:nadanam;kiss:muththam;heart:ithayam nenjukkul;crying:azhugai;dream:kanavugal;angel:devathai dhevathai;darkness:irul;water:thanneer neer;music:isai isaiye',
}
# Time and days (cutouts only: they have no photos). They're in nearly every song and short, so only whole words of our own count, never the beginning of another one ("güneş", "часто").
# How a word is used decides too: "times two" is no clock (SceneWords.MeansTime). Moments and eras have no word here: a clock for them says little.
# yesterday: the calendar's sheets fly back. Without a language's word for "second", "month" where it's also the moon, and "now".
TIMES = {
 'en': 'time:time clock clocks hour hours minute minutes o\'clock;day:day days today tomorrow week weeks month months year years weekend monday tuesday wednesday thursday friday saturday sunday birthday calendar everyday someday;yesterday:yesterday',
 'es': 'time:tiempo tiempos hora horas minuto minutos reloj;day:día días dia dias hoy semana semanas mes meses año años lunes martes miércoles jueves viernes sábado domingo cumpleaños calendario;yesterday:ayer',
 'fr': 'time:temps heure heures minute minutes horloge montre;day:jour jours journée aujourd\'hui demain semaine semaines mois année années ans lundi mardi mercredi jeudi vendredi samedi dimanche anniversaire calendrier;yesterday:hier',
 'de': 'time:zeit zeiten stunde stunden minute minuten uhr uhren;day:tag tage tagen heute woche wochen monat monate jahr jahre jahren montag dienstag mittwoch donnerstag freitag samstag sonntag geburtstag kalender;yesterday:gestern',
 'it': 'time:tempo tempi ore minuto minuti orologio;day:giorno giorni giornata oggi domani settimana settimane mese mesi anno anni lunedì martedì mercoledì giovedì venerdì sabato domenica compleanno calendario;yesterday:ieri',
 'pt': 'time:tempo tempos hora horas minuto minutos relógio;day:dia dias hoje amanhã semana semanas mês meses ano anos sexta sábado domingo aniversário calendário;yesterday:ontem',
 'nl': 'time:tijd tijden uur uren minuut minuten klok;day:dag dagen vandaag week weken maand maanden jaar jaren maandag dinsdag woensdag donderdag vrijdag zaterdag zondag verjaardag kalender;yesterday:gisteren',
 'sv': 'time:tid tiden tider timme timmar minut minuter stund klocka klockan;day:dag dagen dagar idag imorgon vecka veckor månad månader år måndag tisdag onsdag torsdag fredag lördag söndag födelsedag kalender;yesterday:igår',
 'ru': 'time:время времени временем час часы часов минута минуты минут минуту;day:день дня дни дней днем днём сегодня завтра неделя недели неделю месяц месяца год года лет понедельник вторник среда четверг пятница суббота воскресенье календарь;yesterday:вчера',
 'uk': 'time:час часу часи годинник година години годин хвилина хвилини;day:день дні дня днів сьогодні завтра тиждень тижні рік роки років понеділок вівторок середа четвер неділя календар;yesterday:вчора учора',
 'pl': 'time:czas czasu czasy godzina godziny godzin minuta minuty minut zegar;day:dzień dni dnia dziś dzisiaj jutro tydzień tygodnie rok roku lata lat poniedziałek wtorek środa czwartek piątek sobota niedziela kalendarz;yesterday:wczoraj',
 'tr': 'time:zaman zamanı zamanlar zamanla saat saatler saatlerce dakika dakikalar;day:gün günler günü günlerce günlerim bugün yarın hafta haftalar yıl yıllar yıllarca pazartesi salı çarşamba perşembe cuma cumartesi pazar takvim;yesterday:dün',
 'id': 'time:waktu waktumu waktuku jam menit detik saat;day:hari hariku harimu hari-hari besok minggu tahun senin selasa rabu kamis jumat sabtu kalender;yesterday:kemarin',
 'vi': 'time:giờ phút giây;day:ngày tuần tháng năm;yesterday:hôm_qua',
 'el': 'time:ώρα ώρες χρόνος χρόνο λεπτό λεπτά ρολόι;day:μέρα μέρες ημέρα σήμερα αύριο εβδομάδα μήνας μήνες χρόνια δευτέρα παρασκευή σάββατο κυριακή ημερολόγιο;yesterday:χθες χτες',
 'he': 'time:זמן הזמן שעה שעות דקה דקות שעון;day:יום היום ימים מחר שבוע חודש שנה שנים שבת;yesterday:אתמול',
 'ar': 'time:وقت الوقت ساعة الساعة ساعات دقيقة دقائق زمان الزمان زمن الزمن;day:يوم اليوم ايام أيام الأيام أيامي بكرة غدا أسبوع شهر سنة سنين السنين الجمعة;yesterday:امبارح أمس',
 'fa': 'time:وقت زمان ساعت ساعتها دقیقه;day:روز روزها روزی امروز فردا هفته سال سالها سال‌ها جمعه;yesterday:دیروز',
 'ur': 'time:وقت گھڑی گھنٹے زمانہ;day:دن دنوں روز آج ہفتہ سال مہینہ جمعہ اتوار',
 'hi': 'time:वक़्त वक्त समय घड़ी घड़ियाँ घंटे घंटा मिनट ज़माना ज़माने;day:दिन दिनों आज हफ़्ता हफ्ते महीना महीने साल सालों बरस बरसों सोमवार मंगलवार बुधवार गुरुवार शुक्रवार शनिवार रविवार इतवार',
 'hi-latn': 'time:waqt vaqt samay ghadi ghante zamana zamane;day:din dino dinon aaj hafte mahine saal saalon baras barson',
 'mr': 'time:वेळ वेळी काळ तास मिनिट घड्याळ;day:दिवस आज उद्या आठवडा महिना वर्ष वर्षे रविवार;yesterday:काल',
 'bn': 'time:সময় সময়ে ঘণ্টা মিনিট ঘড়ি;day:দিন দিনে দিনের আজ আজকে সপ্তাহ বছর শুক্রবার রবিবার;yesterday:গতকাল',
 'pa': 'time:ਵਕਤ ਸਮਾਂ ਘੜੀ ਘੰਟੇ;day:ਦਿਨ ਦਿਨਾਂ ਅੱਜ ਹਫ਼ਤਾ ਮਹੀਨਾ ਸਾਲ ਸਾਲਾਂ ਐਤਵਾਰ',
 'ta': 'time:நேரம் நேரமே நேரமும் நேரத்தில் நேரத்தில நேரத்துல நேரங்கள் நேரமெல்லாம் காலம் காலமே காலமும் காலங்கள் காலத்தில் காலமெல்லாம் நிமிடம் நிமிடங்கள் நிமிஷம் நொடி நொடியில் நொடிகள் நொடியும் நொடியே கடிகாரம் மணிநேரம் பொழுது பொழுதும்;day:நாள் நாளும் நாளே நாளில் நாளாய் நாளா நாளு நாளை நாளைக்கு நாட்கள் நாட்களாய் நாட்களில் தினம் தினமும் தினமே இன்று இன்றே இன்னைக்கு இன்னிக்கு வாரம் மாதம் மாசம் வருடம் வருடங்கள் வருஷம் ஆண்டு ஆண்டுகள் திங்கள் செவ்வாய் புதன் வியாழன் வெள்ளி சனி நாட்காட்டி;yesterday:நேற்று நேத்து நேற்றே நேத்திக்கு',
 'ta-latn': 'time:neram nerame neramum nerathil nerathula neramellam kaalam kaalame kaalamum kaalamellam nimidam nimisham nodi nodiyil nodigal nodiyum kadigaram pozhudhu pozhuthu;day:naal naalum naale naalil naalu naalai naalaikku naatkal natkal dhinam dhinamum thinam thinamum indru innaikku inniku vaaram maasam maadham varusham varudam;yesterday:netru nethu neththu',
 'te': 'time:సమయం సమయమే సమయంలో కాలం కాలమే నిమిషం గడియారం గంట గంటలు;day:రోజు రోజూ రోజులు రోజున నేడు ఈరోజు రేపు వారం నెల సంవత్సరం ఏడాది దినం ఆదివారం;yesterday:నిన్న',
 'ml': 'time:സമയം സമയമായ് നേരം നേരമായ് കാലം കാലമായ് നിമിഷം നിമിഷങ്ങൾ ഘടികാരം;day:ദിവസം ദിവസങ്ങൾ ദിനം നാൾ നാളുകൾ നാളെ ഇന്ന് ആഴ്ച മാസം വർഷം ഞായർ വെള്ളി;yesterday:ഇന്നലെ',
 'kn': 'time:ಸಮಯ ಸಮಯವೇ ಕಾಲ ನಿಮಿಷ ಗಂಟೆ ಗಡಿಯಾರ;day:ದಿನ ದಿನವೂ ದಿನಗಳು ಇಂದು ಇವತ್ತು ನಾಳೆ ವಾರ ತಿಂಗಳು ವರ್ಷ ವರುಷ ಭಾನುವಾರ;yesterday:ನಿನ್ನೆ',
 'ko': 'time:시간 시간이 시간을 시간은 시간도 시간에 시간들 시계;day:하루 하루가 하루를 하루도 하루하루 오늘 오늘은 오늘도 오늘이 오늘밤 내일 내일은 내일도 날들 날들이 매일 매일매일 일주일 일년 생일 달력 월요일 금요일 토요일 일요일;yesterday:어제 어제는 어제의',
 'ja': 'time:時間 時計 時刻 分間;day:日々 毎日 今日 明日 明後日 一日 誕生日 記念日 週末 日曜日 月曜日 金曜日 土曜日 日曜 金曜 一年 何年 来年 暦;yesterday:昨日 おととい',
 'zh': 'time:时间 時間 时光 時光 时刻 時刻 时钟 時鐘 小时 小時 分钟 分鐘 一秒;day:今天 明天 每天 日子 一天 那天 天天 生日 星期 周末 週末 一年 今年 明年 岁月 歲月 日历;yesterday:昨天 昨日',
 'th': 'time:เวลา นาฬิกา ชั่วโมง นาที วินาที;day:วันนี้ พรุ่งนี้ ทุกวัน วันเกิด วันหนึ่ง สัปดาห์ เดือน ปฏิทิน;yesterday:เมื่อวาน',
}
ids = list(THINGS.values()); ents = {}
for i in range(0, len(ids), 40):
    r = cached(f'names-{i}.json', 'https://www.wikidata.org/w/api.php?' + urllib.parse.urlencode(dict(action='wbgetentities', ids='|'.join(ids[i:i + 40]), props='labels|aliases', format='json')), lambda r: r['entities'])
    ents |= r or sys.exit('no names')
books = collections.defaultdict(lambda: collections.OrderedDict()); wrong = {k: set(v.split()) for k, v in NOT.items()}
def add(lang, word, thing, sure=False):
    lang = SAME.get(lang, lang.split('-')[0] if not lang.endswith('-latn') else lang); lang = SAME.get(lang, lang); w = normal(word)
    if lang == 'ta' and w.endswith('ம்') or lang == 'ml' and w.endswith('ം'): add2(lang, w, thing); w = re.sub('(ம்|ം)$', '', w); w = w if len(w) >= 3 else ''
    elif lang in ('ta', 'te', 'kn', 'ml') and len(w) > 3 and w[-1] in '்్್്': add2(lang, w, thing); w = w[:-1] # the mark goes when an ending follows
    if sure and w or usable(w, lang) and w not in wrong.get(lang, ()): add2(lang, w, thing)
def add2(lang, w, thing): books[lang].setdefault(w, thing)
for lang, text in sorted(MORE.items(), key=lambda m: not m[0].endswith('-none')): # those first, as they're not the other meaning
    lang = lang.removesuffix('-none')
    for part in text.split(';'):
        thing, words = part.split(':')
        if thing in THINGS or thing == 'none':
            for w in words.split(): add(lang, w.replace('_', ' '), thing, True)
for thing, q in THINGS.items(): # its name first: "sun" is also a form of "star"
    for lang, v in ents[q]['labels'].items(): add(lang, v['value'], thing)
missing = []
for thing, q in THINGS.items():
    forms = cached(f'lex/{q}.json', 'https://query.wikidata.org/sparql?' + urllib.parse.urlencode(dict(format='json', query="SELECT DISTINCT ?lang ?f WHERE { ?s wdt:P5137 wd:%s . ?l ontolex:sense ?s ; dct:language/wdt:P218 ?lang ; ontolex:lexicalForm/ontolex:representation ?f . }" % q)), lambda r: [(b['lang']['value'], b['f']['value']) for b in r['results']['bindings']])
    if forms is None: missing.append(thing); continue
    for lang, f in forms: add(lang, f, thing)
    for lang, vs in ents[q].get('aliases', {}).items():
        if lang.split('-')[0] in UNSPACED or not latin(vs[0]['value']): # other alphabets rarely have chance look-alikes
            for v in vs: add(lang, v['value'], thing)
for w in [w for w, t in books['ta'].items() if w.startswith(('ஊட்டி', 'ஒளி')) and t != 'light']: del books['ta'][w] # a town, and light, not rain and lightning
for lang, text in WHOLE.items():
    for part in text.split(';'):
        for w in map(normal, part.split(':')[1].split()):
            if w not in books[lang]: add2(lang, '!' + w, part.split(':')[0])
for lang, text in CHECKED.items():
    for part in text.split(';'):
        for w in map(normal, part.split(':')[1].replace('_', ' ').split(' ') if '_' not in part else [x.replace('_', ' ') for x in part.split(':')[1].split()]):
            if w in wrong.get(lang, ()): continue
            if len(w) < 5 and lang not in UNSPACED and ' ' not in w: w not in books[lang] and add2(lang, '!' + w, part.split(':')[0])
            else: add2(lang, w, part.split(':')[0])
for lang, text in TIMES.items():
    for part in text.split(';'):
        thing, words = part.split(':')
        for w in words.split():
            w = normal(w.replace('_', ' ')); known = books[lang].get(w) or books[lang].get('!' + w)
            if known == 'none' or w in map(normal, 'jour jours روز ימים lat 日曜'.split()): books[lang].pop(w, None); books[lang].pop('!' + w, None); known = None # there was no picture for it before; or it was mistaken for light, sun and sea
            if w and not known: add2(lang, w if lang in UNSPACED or ' ' in w else '!' + w, thing)
            elif known not in (thing, None): print('  kept:', lang, w, 'is', known, 'not', thing)
# ---- The second part: things that only cutouts and drawings show (objects.py). What a word meant before, it still means.
more = sorted({q for qs in OBJECTS.values() for q in qs} | set(ALSO.values())); named = {}
for i in range(0, len(more), 40):
    named |= cached(f'objects{len(more)}-{i}.json', 'https://www.wikidata.org/w/api.php?' + urllib.parse.urlencode(dict(action='wbgetentities', ids='|'.join(more[i:i + 40]), props='labels', format='json')), lambda r: r['entities']) or sys.exit('no names')
unwanted = {k: set(map(normal, v.split())) for k, v in NOT_OBJECTS.items()}
def put(lang, word, thing, mine=False):
    lang = SAME.get(lang, lang.split('-')[0] if not lang.endswith('-latn') else lang); lang = SAME.get(lang, lang); w = normal(word.replace('_', ' '))
    whole, w = w.startswith('!'), w.lstrip('!')
    if ' ' in w: return books[lang].setdefault(w, thing) if mine else None
    if not w or not mine and (not usable(w, lang) or w in unwanted.get(lang, ()) or w in wrong.get(lang, ()) or lang in UNSPACED and len(w) < 2): return
    if w in books[lang] or '!' + w in books[lang]: return
    # A short beginning is also that of other words ("kan", eye; "kandaen", I saw), so it counts whole.
    books[lang]['!' + w if whole else w if lang in UNSPACED or lang in ('ar', 'he') or len(w) >= (2 if lang == 'ko' else 5) else '!' + w] = thing
for source in (INSTEAD, PHRASES, MINE, ALSO_MINE, PAPER):
    for lang, text in source.items():
        for part in text.split(';'):
            thing, words = part.split(':')
            if source is INSTEAD: [books[lang].pop(k + normal(w), None) for w in words.split() for k in ('', '!')]
            for w in words.split(): put(lang, w, thing, True)
for thing, qs in [*OBJECTS.items(), *((t, [q]) for t, q in ALSO.items())]:
    for q in qs:
        for lang, v in named[q].get('labels', {}).items(): put(lang, v['value'], thing)
        for lang, f in (json.load(open(os.path.join(FOLDER, 'lex', q + '.json'), encoding='utf-8')) if os.path.exists(os.path.join(FOLDER, 'lex', q + '.json')) else []): put(lang, f, thing)
lines = ['# Words for things to picture, by language. Made by tools/scenes/words.py from Wikidata (CC0) and a list of our own.']
for lang in sorted(books):
    by = collections.defaultdict(list)
    for w, t in books[lang].items(): by[t].append(w)
    if len(by) >= 8: lines.append(lang + ''.join(f'\t{t}=' + '|'.join(sorted(by[t])) for t in [*THINGS, 'time', 'day', 'yesterday', *OBJECTS, 'none'] if t in by))
open(OUT, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines) + '\n')
print(len(lines) - 1, 'languages,', sum(map(len, books.values())), 'words,', os.path.getsize(OUT) // 1024, 'KB; forms missing for', missing)
