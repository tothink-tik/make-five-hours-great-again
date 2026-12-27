# 显示语言 · Display languages

点击标题栏的地球图标，选择语言并保存，无需重启。默认跟随 Windows 的显示语言。如果没有匹配的语言，使用英文。语言包内置于程序，不需要联网翻译。切换语言不会更改已保存的提示词、原对话、模型参数或过去的运行记录。

Select the globe in the title bar, choose your language and save. The system option follows the Windows display language with English as the fallback. Language packs are embedded. Saved prompts, chats, model settings and old log entries keep their original content.

内置 30 个语言预设。「跟随系统」单独列出。中文和西班牙语各有两个地区选项。系统自动匹配时，香港和澳门的繁体中文环境使用繁體中文，美洲地区的西班牙语使用 Español (Latinoamérica)，葡萄牙语使用 Português (Brasil)。用户手动选定的语言优先。

There are 30 presets plus the system option. Chinese and Spanish each have two variants. In system mode, Traditional Chinese in Hong Kong and Macao maps to 繁體中文, Spanish in the Americas to Español (Latinoamérica), and Portuguese to Português (Brasil). A saved selection takes precedence.

## 离线预览 · Offline preview

先退出其他离线演示，在解压目录打开 PowerShell，把下方命令中的语言代码改成表格中的任意一项。

Exit any other offline demo. From the extracted directory, run the following command in PowerShell with a code from the table.

~~~powershell
.\让五小时再次伟大.exe --demo --lang=en
~~~

预览不读写日常配置，也不发起真实请求。MCP 工具说明采用系统语言。插件的注册标识、模型 ID 和 Windows 文件名保持不变。

Preview mode leaves your normal profile untouched and sends no requests. MCP tool descriptions use the system language. Plugin identifiers, model IDs and Windows filenames stay fixed.

| Language | Code | Settings | Display language | Save settings |
| --- | --- | --- | --- | --- |
| 简体中文 | zh-CN | 设置 | 界面语言 | 保存设置 |
| 繁體中文 | zh-TW | 設定 | 顯示語言 | 儲存設定 |
| English | en | Settings | Display language | Save settings |
| 日本語 | ja | 設定 | 表示言語 | 設定を保存 |
| 한국어 | ko | 설정 | 표시 언어 | 설정 저장 |
| Bahasa Indonesia | id | Pengaturan | Bahasa tampilan | Simpan pengaturan |
| Bahasa Melayu | ms | Tetapan | Bahasa paparan | Simpan tetapan |
| Deutsch | de | Einstellungen | Anzeigesprache | Einstellungen speichern |
| Español (España) | es-ES | Ajustes | Idioma de la interfaz | Guardar ajustes |
| Español (Latinoamérica) | es-419 | Configuración | Idioma de la interfaz | Guardar configuración |
| Filipino | fil | Mga setting | Wika ng interface | I-save ang mga setting |
| Français | fr | Paramètres | Langue d’affichage | Enregistrer les paramètres |
| Italiano | it | Impostazioni | Lingua dell’interfaccia | Salva impostazioni |
| Nederlands | nl | Instellingen | Weergavetaal | Instellingen opslaan |
| O‘zbekcha | uz | Sozlash | Interfeys tili | Sozlamalarni saqlash |
| Polski | pl | Ustawienia | Język interfejsu | Zapisz ustawienia |
| Português (Brasil) | pt-BR | Configurações | Idioma da interface | Salvar configurações |
| Română | ro | Setări | Limba interfeței | Salvează setările |
| Suomi | fi | Asetukset | Näyttökieli | Tallenna asetukset |
| Svenska | sv | Inställningar | Visningsspråk | Spara inställningar |
| Tiếng Việt | vi | Cài đặt | Ngôn ngữ hiển thị | Lưu cài đặt |
| Türkçe | tr | Ayarlar | Arayüz dili | Ayarları kaydet |
| Čeština | cs | Nastavení | Jazyk rozhraní | Uložit nastavení |
| Русский | ru | Настройки | Язык интерфейса | Сохранить настройки |
| Українська | uk | Налаштування | Мова інтерфейсу | Зберегти налаштування |
| Қазақша | kk | Баптау | Интерфейс тілі | Баптауларды сақтау |
| हिन्दी | hi | सेटिंग | इंटरफ़ेस की भाषा | सेटिंग सहेजें |
| বাংলা | bn | সেটিংস | ইন্টারফেসের ভাষা | সেটিংস সংরক্ষণ |
| සිංහල | si | සැකසුම් | අතුරුමුහුණතේ භාෂාව | සැකසුම් සුරකින්න |
| ไทย | th | ตั้งค่า | ภาษาที่แสดง | บันทึกการตั้งค่า |

[简体中文](../README.md) · [繁體中文](../README.zh-TW.md) · [English](../README.en.md)
