// Programs of blocks for the objects of a game. Blockly draws them, blocks.json says which there are and what they are in C#, and the
// engine writes the script (Blocks/BlockCompiler.cs) into Scripts/Blocks.
const polish = navigator.language.toLowerCase().startsWith('pl')
const w = polish ? {
  search: 'Znajdź blok', fresh: '+ Nowy obiekt', tidy: 'Uporządkuj', code: 'Pokaż C#', blocks: 'Pokaż bloki', remove: 'Usuń', saving: 'Zapisuję…', saved: 'Zapisane', offline: 'Edytor nie odpowiada. Bloki nie są zapisane.', cancel: 'Anuluj',
  name: 'Nazwa obiektu, np. Player albo Coin. Litery bez polskich znaków i cyfry.', badName: 'Litery bez polskich znaków i cyfry, zacznij od litery.', sure: n => `Usunąć bloki „${n}” razem ze skryptem?`, broken: 'Niedokończone', show: 'Pokaż',
  how: 'W edytorze wybierz obiekt na scenie, kliknij Add Component i wpisz tę nazwę. Każdy obiekt z tym komponentem robi to, co mówią bloki.', empty: 'Zacznij od nowego obiektu: gracza, monety albo wroga.', noFiles: 'w projekcie nie ma takich plików', noThings: 'na scenie nie ma obiektów', missing: 'brak pliku',
  cats: { events: 'Zdarzenia', control: 'Kontrola', motion: 'Ruch', physics: 'Fizyka', looks: 'Wygląd', sound: 'Dźwięk', objects: 'Obiekty', input: 'Sterowanie', numbers: 'Liczby', texts: 'Teksty', variables: 'Zmienne', lists: 'Listy', own: 'Moje bloki', mine: 'Z moich skryptów' },
  kinds: { '': 'Własna każdego obiektu', Game: 'Jedna dla całej gry', Text: 'Tekst dla całej gry', Numbers: 'Listy liczb', Texts: 'Listy tekstów' }, make: { '': 'Nowa zmienna obiektu', Game: 'Nowa zmienna gry', Text: 'Nowy tekst', Numbers: 'Nowa lista liczb', Texts: 'Nowa lista tekstów' }, variable: { Game: 'punkty', Text: 'napis', Numbers: 'liczby', Texts: 'imiona' },
} : {
  search: 'Find a block', fresh: '+ New object', tidy: 'Tidy up', code: 'Show C#', blocks: 'Show blocks', remove: 'Delete', saving: 'Saving…', saved: 'Saved', offline: 'The editor does not answer. The blocks are not saved.', cancel: 'Cancel',
  name: 'A name for the object, like Player or Coin. Letters and digits.', badName: 'Letters and digits, and a letter first.', sure: n => `Delete the blocks of “${n}” and their script?`, broken: 'Not finished', show: 'Show',
  how: 'In the editor pick an object in the scene, press Add Component and type this name. Every object with it does what the blocks say.', empty: 'Begin with a new object: a player, a coin, an enemy.', noFiles: 'the project has no such files', noThings: 'the scene has no objects', missing: 'the file is gone',
  cats: { events: 'Events', control: 'Control', motion: 'Motion', physics: 'Physics', looks: 'Looks', sound: 'Sound', objects: 'Objects', input: 'Keys and mouse', numbers: 'Numbers', texts: 'Texts', variables: 'Variables', lists: 'Lists', own: 'My blocks', mine: 'From my scripts' },
  kinds: { '': 'Each object has its own', Game: 'One for the whole game', Text: 'A text for the whole game', Numbers: 'Lists of numbers', Texts: 'Lists of texts' }, make: { '': 'New variable of the object', Game: 'New variable of the game', Text: 'New text', Numbers: 'New list of numbers', Texts: 'New list of texts' }, variable: { Game: 'points', Text: 'words', Numbers: 'numbers', Texts: 'names' },
}
const HUES = { events: 45, control: 120, motion: 212, physics: 190, looks: 290, sound: 325, objects: 15, input: 175, numbers: 230, texts: 160, variables: 30, lists: 265, own: 350, mine: 350 }
const CHECK = { Number: 'Number', Text: 'String', Bool: 'Boolean', Object: 'Object' }
const BUILTIN = {
  control: ['controls_repeat_ext', 'controls_for', 'controls_whileUntil', 'controls_if', { type: 'controls_if', extraState: { hasElse: true } }, 'controls_flow_statements', 'logic_compare', 'logic_operation', 'logic_negate', 'logic_boolean', 'logic_ternary'],
  numbers: ['math_number', 'math_arithmetic', 'math_random_int', 'math_modulo', 'math_round', 'math_single', 'math_trig', 'math_constrain'],
  texts: ['text', 'text_join', 'text_length'],
}
const FILL = { controls_repeat_ext: { TIMES: 10 }, controls_for: { FROM: 1, TO: 10, BY: 1 }, logic_compare: { A: 0, B: 0 }, math_arithmetic: { A: 1, B: 1 }, math_random_int: { FROM: 1, TO: 6 }, math_modulo: { DIVIDEND: 10, DIVISOR: 3 }, math_round: { NUM: 1.5 }, math_single: { NUM: 9 }, math_trig: { NUM: 45 }, math_constrain: { VALUE: 50, LOW: 1, HIGH: 100 }, text_join: { ADD0: 'a', ADD1: 'b' }, text_length: { VALUE: 'abc' } }

const $ = id => document.getElementById(id)
const el = (tag, props = {}, ...children) => { const e = Object.assign(document.createElement(tag), props); e.append(...children.filter(Boolean)); return e }
const ask = async (what, options = {}) => { const a = await fetch('api/' + what, { ...options, headers: { 'X-Borealise-Blocks': '1' } }); if (!a.ok) throw new Error(a.status); return a.json() }

let project, table, workspace, file = null, quiet = false, timer = 0, code = ''

const script = src => new Promise((done, failed) => document.head.append(el('script', { src, onload: done, onerror: failed })))
const state = (text, bad = false) => { $('state').textContent = text; $('state').classList.toggle('bad', bad) }

function define() {
  /** Names and files of the project. One that is gone stays written there: nothing is changed behind anybody's back. */
  class ProjectField extends Blockly.FieldDropdown {
    constructor(kind) {
      super(function () {
        const known = kind ? (project.assets[kind] ?? []) : project.things.map(t => [t, t]), now = this?.wanted
        const options = now && !known.some(k => k[1] === now) ? [[kind ? w.missing : now, now], ...known] : known
        return options.length ? options : [[kind ? w.noFiles : w.noThings, '']]
      })
    }
    doClassValidate_(value) { this.wanted = value; this.getOptions?.(false); return value }
    static fromJson(options) { return new ProjectField(options.kind) }
  }
  Blockly.fieldRegistry.register('project_field', ProjectField)
  Blockly.defineBlocksWithJsonArray(table.map(row => {
    const args = [], message0 = row[polish ? 'pl' : 'en'].replace(/%([A-Z]+)/g, (_, name) => `%${args.push(argument(name, row.args[name]))}`)
    return { type: row.type, message0, args0: args, inputsInline: true, colour: HUES[row.cat], tooltip: row.kind === 'hat' ? '' : row.cs,
      ...(row.kind === 'value' ? { output: CHECK[row.out] ?? null } : row.kind === 'do' ? { previousStatement: null, nextStatement: null } : { nextStatement: null }) }
  }))
}

function argument(name, arg) {
  if (arg.thing) return { type: 'project_field', name }
  if (arg.asset) return { type: 'project_field', name, kind: arg.asset }
  if (arg.pick) return { type: 'field_dropdown', name, options: arg.pick.map(([value, en, pl]) => [polish ? pl : en, value]) }
  if (arg.num != null) return { type: 'field_number', name, value: arg.num, min: 0 }
  if (arg.text) return { type: 'field_input', name, text: arg.text[polish ? 1 : 0] }
  if (arg.do) return { type: 'input_statement', name }
  if (arg.var) { const types = [arg.var].flat(); return { type: 'field_variable', name, variableTypes: types, defaultType: types[0], variable: w.variable[types[0]] } }
  return { type: 'input_value', name, ...(arg.in == null || arg.in === 'Text' ? {} : { check: arg.in === 'Number' ? ['Number', 'Boolean'] : CHECK[arg.in] }) }
}

const shadow = value => ({ shadow: typeof value === 'number' ? { type: 'math_number', fields: { NUM: value } } : { type: 'text', fields: { TEXT: value } } })
function offered(row, fields = {}) {
  const inputs = {}
  for (const [name, arg] of Object.entries(row.args ?? {})) {
    if (!('in' in arg)) continue
    if (arg.in === 'Number' || arg.in == null) inputs[name] = shadow(arg.is ?? 0)
    else if (arg.in === 'Text') inputs[name] = shadow(arg.is ?? '')
    else if (arg.in === 'Object' && name !== 'TO' && name !== 'B') inputs[name] = { shadow: { type: 'be_me' } }
  }
  return { kind: 'block', type: row.type, inputs, fields }
}
const builtin = one => { const block = typeof one === 'string' ? { type: one } : one; return { kind: 'block', ...block, inputs: Object.fromEntries(Object.entries(FILL[block.type] ?? {}).map(([k, v]) => [k, shadow(v)])) } }
const of = cat => [...(BUILTIN[cat] ?? []).map(builtin), ...table.filter(r => r.cat === cat && !r.args?.VAR).map(r => offered(r))]

function variables(types) {
  return types.flatMap(type => {
    const all = workspace.getVariableMap().getVariablesOfType(type), first = all[0], field = v => ({ VAR: { id: v.getId(), name: v.getName(), type } })
    const blocks = !first ? [] : type === '' ? [{ kind: 'block', type: 'variables_set', fields: field(first), inputs: { VALUE: shadow(0) } }, { kind: 'block', type: 'math_change', fields: field(first), inputs: { DELTA: shadow(1) } }, ...all.map(v => ({ kind: 'block', type: 'variables_get', fields: field(v) }))]
      : table.filter(r => r.args?.VAR && [r.args.VAR.var].flat().includes(type)).map(r => offered(r, field(first)))
    return [{ kind: 'label', text: w.kinds[type] }, { kind: 'button', text: w.make[type], callbackKey: 'make' + type }, ...blocks]
  })
}

function toolbox() {
  const category = c => ({ kind: 'category', name: w.cats[c], colour: HUES[c], contents: of(c) })
  return { kind: 'categoryToolbox', contents: [...['events', 'control', 'motion', 'physics', 'looks', 'sound', 'objects', 'input', 'numbers', 'texts'].map(category),
    { kind: 'category', name: w.cats.variables, colour: HUES.variables, custom: 'VARS' }, { kind: 'category', name: w.cats.lists, colour: HUES.lists, custom: 'LISTS' }, { kind: 'category', name: w.cats.own, colour: HUES.own, custom: 'PROCEDURE' },
    ...(table.some(r => r.cat === 'mine') ? [category('mine')] : [])] }
}

function asked(text, value, done) {
  const input = value === null ? null : el('input', { value, maxLength: 60 }), box = el('dialog')
  let answer = null
  box.append(el('form', { method: 'dialog', onsubmit: () => { answer = input ? input.value.trim() : true } }, el('p', { textContent: text }), input, el('div', {}, el('button', { className: 'main', textContent: 'OK' }), el('button', { type: 'button', textContent: w.cancel, onclick: () => box.close() }))))
  box.onclose = () => { box.remove(); done(answer) }
  document.body.append(box)
  box.showModal()
  input?.select()
}

function files() {
  $('files').replaceChildren(...project.files.map(name => { const b = el('button', { textContent: name, onclick: () => { location.hash = name } }); b.setAttribute('aria-current', name === file); return b }))
  $('how').textContent = project.files.length ? w.how : w.empty
  for (const id of ['tidy', 'code', 'remove', 'search']) $(id).disabled = !file
  $('stacks').style.visibility = file ? '' : 'hidden'
}

async function open(name) {
  await keep()
  file = project.files.includes(name) ? name : null
  document.title = file ? `${file} · ${project.name}` : project.name
  showCode(false)
  files()
  problems([])
  state('')
  quiet = true
  workspace.clear()
  if (file) {
    const read = await ask('file?name=' + file)
    code = read.code
    Blockly.serialization.workspaces.load(read.blocks, workspace, { recordUndo: false })
    workspace.clearUndo()
    workspace.scrollCenter()
  }
  setTimeout(() => { quiet = false }, 50)
}

let waiting = false
async function keep() {
  clearTimeout(timer)
  if (!waiting || !file) return
  waiting = false
  try {
    const answer = await ask('file?name=' + file, { method: 'PUT', body: JSON.stringify(Blockly.serialization.workspaces.save(workspace)) })
    code = answer.code ?? code
    problems(answer.problems)
    state(w.saved)
  } catch { waiting = true; state(w.offline, true); timer = setTimeout(keep, 3000) }
}

function problems(list) {
  $('problems').hidden = !list.length
  $('problems').replaceChildren(...list.map(p => el('p', {}, p.block ? el('button', { textContent: w.show, onclick: () => { showCode(false); workspace.centerOnBlock(p.block); const b = workspace.getBlockById(p.block); if (b) Blockly.getFocusManager().focusNode(b) } }) : null, p.what)))
  const said = new Map(list.map(p => [p.block, p.what])), before = quiet
  quiet = true
  for (const block of workspace.getAllBlocks(false)) block.setWarningText(said.get(block.id) ?? null)
  quiet = before
}

function showCode(on) { $('cs').hidden = !on; $('stacks').hidden = on; $('cs').textContent = code; $('code').textContent = on ? w.blocks : w.code; if (!on) Blockly.svgResize(workspace) }

function tidy() {
  Blockly.Events.setGroup(true)
  const stacks = workspace.getTopBlocks(true).map(block => ({ block, ...block.getHeightWidth() })), all = stacks.reduce((sum, s) => sum + s.height + 40, 0)
  const tall = Math.max(all / Math.max(Math.round(Math.sqrt(all / 900)), 1), ...stacks.map(s => s.height))
  let x = 0, y = 0, wide = 0
  for (const { block, height, width } of stacks) {
    if (y > 0 && y + height > tall) { x += wide + 60; y = wide = 0 }
    const at = block.getRelativeToSurfaceXY()
    block.moveBy(x - at.x, y - at.y)
    y += height + 40
    wide = Math.max(wide, width)
  }
  Blockly.Events.setGroup(false)
  workspace.scrollCenter()
}

function find(text) {
  const words = text.toLowerCase().split(/\s+/).filter(Boolean), flyout = workspace.getToolbox().getFlyout()
  if (!words.length) { workspace.getToolbox().clearSelection(); return flyout.hide() }
  flyout.show(table.filter(r => !r.args?.VAR && words.every(x => (r.en + ' ' + r.pl + ' ' + JSON.stringify(r.args ?? '')).toLowerCase().includes(x))).slice(0, 20).map(r => offered(r)))
}

$('new').textContent = w.fresh; $('tidy').textContent = w.tidy; $('code').textContent = w.code; $('remove').textContent = w.remove; $('search').placeholder = w.search
project = await ask('project')
table = project.table
$('game').textContent = project.name
for (const src of ['blockly_compressed.js', 'blocks_compressed.js', `msg/${polish ? 'pl' : 'en'}.js`]) await script('vendor/blockly/' + src)
define()
Blockly.dialog.setPrompt(asked)
Blockly.dialog.setConfirm((text, done) => asked(text, null, yes => done(!!yes)))
Blockly.dialog.setAlert((text, done) => asked(text, null, () => done?.()))
const theme = Blockly.Theme.defineTheme('borealise', { base: Blockly.Themes.Zelos, startHats: true, fontStyle: { family: 'system-ui, sans-serif', size: 11 },
  componentStyles: { workspaceBackgroundColour: '#15161c', toolboxBackgroundColour: '#1d1f27', toolboxForegroundColour: '#e9eaf1', flyoutBackgroundColour: '#222430', flyoutForegroundColour: '#a2a7ba', flyoutOpacity: 0.97, scrollbarColour: '#454a5e', insertionMarkerColour: '#6ff0c0', cursorColour: '#6ff0c0' } })
workspace = Blockly.inject($('stacks'), { toolbox: toolbox(), renderer: 'zelos', theme, media: 'vendor/blockly/media/', sounds: false, trashcan: true, move: { scrollbars: true, drag: true, wheel: true }, zoom: { controls: true, startScale: 0.8, maxScale: 2, minScale: 0.3, pinch: true }, grid: { spacing: 28, length: 2, colour: '#2a2d3a', snap: false } })
workspace.registerToolboxCategoryCallback('VARS', () => variables(['Game', '', 'Text']))
workspace.registerToolboxCategoryCallback('LISTS', () => variables(['Numbers', 'Texts']))
for (const type of ['', 'Game', 'Text', 'Numbers', 'Texts']) workspace.registerButtonCallback('make' + type, () => Blockly.Variables.createVariableButtonHandler(workspace, () => workspace.refreshToolboxSelection(), type))
workspace.addChangeListener(event => {
  if (quiet || event.isUiEvent || workspace.isDragging() || !file) return
  waiting = true
  state(w.saving)
  clearTimeout(timer)
  timer = setTimeout(keep, 500)
})
$('search').oninput = () => find($('search').value)
$('tidy').onclick = tidy
$('code').onclick = async () => { await keep(); showCode($('cs').hidden) }
$('new').onclick = () => asked(w.name, '', async name => {
  if (name === null) return
  if (!/^[A-Za-z][A-Za-z0-9_]{0,59}$/.test(name)) return asked(w.badName, null, () => $('new').click())
  if (!project.files.includes(name)) {
    const answer = await ask('file?name=' + name, { method: 'PUT', body: JSON.stringify({ blocks: { languageVersion: 0, blocks: [{ type: 'be_start', x: 40, y: 40 }, { type: 'be_frame', x: 40, y: 160 }] } }) })
    if (answer.problems.length) return asked(answer.problems[0].what, null, () => {})
    project = await ask('project')
  }
  location.hash = name
})
$('remove').onclick = () => asked(w.sure(file), null, async yes => { if (!yes) return; waiting = false; await ask('file?name=' + file, { method: 'DELETE' }); project = await ask('project'); file = null; location.hash = '' ; open(null) })
const here = () => decodeURIComponent(location.hash.slice(1))
addEventListener('hashchange', () => open(here()))
addEventListener('beforeunload', event => { if (waiting) { keep(); event.preventDefault() } })
addEventListener('focus', async () => { try { const fresh = await ask('project'); if (JSON.stringify(fresh.files) !== JSON.stringify(project.files)) { project = fresh; files() } else project = fresh } catch { /* said when it saves */ } }) // new objects and files of the editor
new ResizeObserver(() => Blockly.svgResize(workspace)).observe($('stacks'))
await open(here() || project.files[0])
