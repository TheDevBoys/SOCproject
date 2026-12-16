// Maakt ocsf-alerts.json: fictieve alerts in OCSF-formaat (Detection Finding, class 2004).
//
//   node backend/testdata/generate-ocsf-alerts.mjs [einddatum]
//
// Zonder einddatum eindigt de reeks nu. De import weigert alerts ouder dan een jaar: draai dit
// script opnieuw als het bestand te oud wordt. Met dezelfde einddatum komt er hetzelfde bestand uit.
// Alle IP-adressen, domeinen en hashes zijn verzonnen (RFC 5737 en .example).
import { writeFileSync } from 'node:fs'

const end = process.argv[2] ? Date.parse(process.argv[2]) : Date.now()
const alertsPerCustomer = 400 // de import accepteert maximaal 500 alerts per verzoek
const days = 30

// De klanten uit de DevDataSeeder, met het begin van hun hostnamen.
const customers = [['Bank Alpha', 'BA'], ['Care Beta', 'CB'], ['Municipality Gamma', 'MG']]

// Ernst: OCSF severity_id, naam en de grenzen van de score.
const severities = { Low: [2, 10, 39], Medium: [3, 40, 64], High: [4, 65, 84], Critical: [5, 85, 99] }

// Bron, titel, ernst, hoe vaak het voorkomt en welke sporen erbij horen.
const scenarios = [
  ['SIEM', 'Policy violation: USB storage device connected', 'Low', 12, ['user']],
  ['EDR', 'Outdated software detected', 'Low', 10, ['file']],
  ['NDR', 'Blocked outbound connection', 'Low', 12, ['ip']],
  ['SIEM', 'Sign-in outside business hours', 'Low', 11, ['ip', 'user']],
  ['SIEM', 'Multiple failed sign-in attempts', 'Medium', 10, ['ip', 'user']],
  ['NDR', 'Port scan from external address', 'Medium', 8, ['ip']],
  ['EDR', 'Malware blocked on workstation', 'Medium', 7, ['file']],
  ['SIEM', 'Suspicious link clicked in email', 'Medium', 5, ['domain', 'user']],
  ['SIEM', 'Successful sign-in after phishing', 'High', 5, ['ip', 'user']],
  ['NDR', 'Traffic to known command and control server', 'High', 6, ['ip', 'domain']],
  ['EDR', 'Malicious script executed', 'High', 6, ['file', 'user']],
  ['EDR', 'Ransomware behaviour: mass file encryption', 'Critical', 3, ['file']],
  ['NDR', 'Large data transfer to unknown destination', 'Critical', 3, ['ip', 'domain']],
  ['SIEM', 'Administrator account compromised', 'Critical', 2, ['ip', 'user']],
]

// Vaste reeks "willekeurige" getallen (mulberry32), zodat de uitkomst herhaalbaar is.
let seed = 20261216
function random() {
  seed = (seed + 0x6d2b79f5) | 0
  let t = Math.imul(seed ^ (seed >>> 15), 1 | seed)
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296
}
const between = (min, max) => min + Math.floor(random() * (max - min + 1))
const pick = list => list[between(0, list.length - 1)]
const hex = length => Array.from({ length }, () => between(0, 15).toString(16)).join('')

const deck = scenarios.flatMap(scenario => Array(scenario[3]).fill(scenario))
const userNames = ['a.jacobs', 'b.willems', 'c.dijkstra', 'd.vos', 'e.peters', 'f.hermans', 'svc-backup', 'admin']
const domains = ['login-update.example', 'cdn-files.example', 'secure-portal.example', 'invoice-view.example']
const files = ['invoice.docm', 'update.exe', 'setup.ps1', 'report.js']

// Elk spoor staat op zijn eigen plek in "evidences"; "name" in de observable verwijst daarnaar.
function addTrace(kind, evidence, observables) {
  const add = (name, type_id, type, value) => observables.push({ name: `evidences[0].${name}`, type_id, type, value })

  if (kind === 'ip') {
    const ip = `${pick(['192.0.2', '198.51.100', '203.0.113'])}.${between(1, 254)}`
    evidence.dst_endpoint = { ...evidence.dst_endpoint, ip }
    add('dst_endpoint.ip', 2, 'IP Address', ip)
  } else if (kind === 'domain') {
    const hostname = pick(domains)
    evidence.dst_endpoint = { ...evidence.dst_endpoint, hostname }
    add('dst_endpoint.hostname', 1, 'Hostname', hostname)
  } else if (kind === 'file') {
    const value = hex(64)
    evidence.file = { name: pick(files), type_id: 1, hashes: [{ algorithm_id: 3, algorithm: 'SHA-256', value }] }
    add('file.hashes[0].value', 8, 'Hash', value)
  } else {
    const name = pick(userNames)
    evidence.actor = { user: { name } }
    add('actor.user.name', 4, 'User Name', name)
  }
}

function createAlert([customer, prefix], number) {
  const [source, title, severity, , traces] = pick(deck)
  const [severity_id, minScore, maxScore] = severities[severity]
  const time = end - between(0, days * 24 * 60 * 60 * 1000)
  const hostname = `${prefix}-${pick(['WKS', 'SRV', 'LAP'])}-${String(between(1, 250)).padStart(4, '0')}`
  const ip = `10.${between(0, 20)}.${between(0, 255)}.${between(1, 254)}`
  const evidence = {}
  const observables = [{ name: 'device.ip', type_id: 2, type: 'IP Address', value: ip }]
  traces.forEach(kind => addTrace(kind, evidence, observables))

  return {
    class_uid: 2004, class_name: 'Detection Finding', category_uid: 2, category_name: 'Findings',
    activity_id: 1, activity_name: 'Create', type_uid: 200401, status_id: 1, status: 'New',
    time, severity_id, severity, risk_score: between(minScore, maxScore),
    metadata: { version: '1.5.0', tenant_uid: customer, product: { name: source, vendor_name: 'DevBoyz mockdata' } },
    finding_info: {
      uid: `${prefix}-${String(number).padStart(5, '0')}`, title, created_time: time,
      desc: `${title} on ${hostname}. Reported by ${source}.`,
    },
    device: { hostname, ip, type_id: 0 },
    evidences: [evidence],
    observables,
  }
}

const alerts = customers
  .flatMap(customer => Array.from({ length: alertsPerCustomer }, (_, index) => createAlert(customer, index + 1)))
  .sort((a, b) => a.time - b.time)

// Eén alert per regel: leesbaar in Git en toch compact.
const file = new URL('ocsf-alerts.json', import.meta.url)
writeFileSync(file, `[\n${alerts.map(alert => JSON.stringify(alert)).join(',\n')}\n]\n`)

const count = key => JSON.stringify(Object.fromEntries(Object.entries(Object.groupBy(alerts, key)).map(([name, list]) => [name, list.length])))
console.log(`${alerts.length} alerts`, count(alert => alert.metadata.tenant_uid), count(alert => alert.severity), count(alert => alert.metadata.product.name))
