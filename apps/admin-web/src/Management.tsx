import { useRef, useState } from 'react';
import { Profitability } from './Incidents';
import { CustomerDirectory } from './CustomerDirectory';
import { CourierHistory } from './CourierHistory';
import { api, date, localInput, money, utc } from './api';
import {
  Check,
  Empty,
  ErrorBox,
  Field,
  Form,
  Loading,
  Modal,
  ModeBadge,
  Table,
  check,
  num,
  useData,
  val,
} from './components';
import {
  courierStatuses,
  modes,
  type Courier,
  type Customer,
  type Ledger,
  type Mode,
  type Slot,
  type Tariff,
  type TariffPublication,
  type TariffRuleKey,
  type TariffRules,
  type InternalUser,
  type User,
  type Zone,
} from './types';
export interface PageProps {
  revision: number;
  refresh: () => void;
  canOperate: boolean;
  isAdmin: boolean;
}

export function CatalogPage({
  kind,
  revision,
  refresh,
  canOperate,
}: PageProps & { kind: 'customers' | 'couriers' }) {
  const [edit, setEdit] = useState<Customer | Courier | null | undefined>();
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [directory, setDirectory] = useState<Customer | null>(null);
  const [courierHistory, setCourierHistory] = useState<Courier | null>(null);
  const [matchReview, setMatchReview] = useState<{ fingerprint: string; items: Customer[] }>();
  const checkedRequest = useRef('');
  const customer = kind === 'customers';
  const query = new URLSearchParams({ page: String(page), q: search }).toString();
  const { data, error, loading } = useData<{
    total: number;
    page: number;
    items: (Customer | Courier)[];
  }>(`/${kind}?${query}`, revision);
  const list = data?.items;
  return (
    <>
      <div className="section-toolbar">
        <input
          className="search"
          aria-label="Buscar por nombre o teléfono"
          placeholder="Buscar por nombre o teléfono…"
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
        />
        {canOperate && (
          <button className="primary" onClick={() => setEdit(null)}>
            + {customer ? 'Nuevo cliente' : 'Nuevo repartidor'}
          </button>
        )}
      </div>
      <ErrorBox message={error} />
      {loading && !data && <Loading />}
      <section className="panel">
        {list?.length ? (
          <Table
            headers={
              customer
                ? ['Nombre', 'Contacto', 'Tipo', 'Estado', 'Acciones']
                : ['Repartidor', 'Contacto', 'Disponibilidad', 'Capacidad', 'Acciones']
            }
          >
            {list.map((x) => (
              <tr key={x.id}>
                <td>
                  <strong>{x.name}</strong>
                  {customer && <small>{(x as Customer).address}</small>}
                </td>
                <td>{x.phone}</td>
                <td>
                  {customer ? (
                    (x as Customer).business ? (
                      'Empresa'
                    ) : (
                      'Persona'
                    )
                  ) : (
                    <span className={`badge courier-${(x as Courier).status}`}>
                      {courierStatuses[(x as Courier).status]}
                    </span>
                  )}
                </td>
                <td>
                  {customer ? (
                    (x as Customer).active ? (
                      <span className="badge tone-positive">Activo</span>
                    ) : (
                      <span className="badge">Inactivo</span>
                    )
                  ) : (
                    `${(x as Courier).capacityKg} kg · ${(x as Courier).maxConcurrentOrders} pedido(s)`
                  )}
                </td>
                <td>
                  <div className="record-actions">
                    {customer ? (
                      <button className="text-button" onClick={() => setDirectory(x as Customer)}>
                        Detalle e historial
                      </button>
                    ) : (
                      <button className="text-button" onClick={() => setCourierHistory(x as Courier)}>
                        Servicios e historial
                      </button>
                    )}
                    {canOperate && <button onClick={() => setEdit(x)}>Editar</button>}
                  </div>
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          !loading && <Empty />
        )}
        <div className="pagination">
          <span>
            {data?.total ?? 0} registros · Página {page}
          </span>
          <div>
            <button disabled={page === 1} onClick={() => setPage((x) => x - 1)}>
              Anterior
            </button>
            <button disabled={page * 50 >= (data?.total ?? 0)} onClick={() => setPage((x) => x + 1)}>
              Siguiente
            </button>
          </div>
        </div>
      </section>
      {edit !== undefined && (
        <Modal
          title={edit ? 'Editar registro' : customer ? 'Nuevo cliente' : 'Nuevo repartidor'}
          onClose={() => {
            setEdit(undefined);
            setMatchReview(undefined);
          }}
        >
          <Form
            onDone={() => {
              setEdit(undefined);
              setMatchReview(undefined);
              refresh();
            }}
            onSubmit={async (f, key) => {
              if (customer && !edit && checkedRequest.current !== key) {
                const query = new URLSearchParams({ name: val(f, 'name'), phone: val(f, 'phone') });
                const fingerprint = query.toString();
                const matches = await api<Customer[]>(`/customers/matches?${query}`);
                if (
                  matches.length &&
                  (matchReview?.fingerprint !== fingerprint || !check(f, 'similarReviewed'))
                ) {
                  setMatchReview({ fingerprint, items: matches });
                  throw new Error('Revisa las coincidencias antes de guardar otra ficha.');
                }
                checkedRequest.current = key;
              }
              await api(
                `/${kind}${edit ? `/${edit.id}` : ''}`,
                customer
                  ? {
                      name: val(f, 'name'),
                      phone: val(f, 'phone'),
                      email: val(f, 'email') || null,
                      address: val(f, 'address'),
                      business: val(f, 'customerType') === 'business',
                      active: !edit || check(f, 'active'),
                      version: edit?.version ?? 0,
                    }
                  : {
                      name: val(f, 'name'),
                      phone: val(f, 'phone'),
                      status: val(f, 'status'),
                      capacityKg: num(f, 'capacityKg'),
                      maxConcurrentOrders: num(f, 'maxConcurrentOrders'),
                      restrictions: val(f, 'restrictions'),
                      version: edit?.version ?? 0,
                    },
                edit ? 'PUT' : 'POST',
                key,
              );
            }}
          >
            {customer && (
              <Field label="Tipo de cliente">
                <select
                  name="customerType"
                  defaultValue={(edit as Customer | null)?.business ? 'business' : 'person'}
                >
                  <option value="person">Persona</option>
                  <option value="business">Empresa</option>
                </select>
              </Field>
            )}
            <div className="form-grid">
              <Field
                label="Nombre"
                hint={
                  customer
                    ? 'Nombre completo para persona, o nombre comercial o razón social para empresa.'
                    : undefined
                }
              >
                <input
                  name="name"
                  defaultValue={edit?.name}
                  maxLength={160}
                  required
                  onChange={() => setMatchReview(undefined)}
                />
              </Field>
              <Field label="Teléfono">
                <input
                  name="phone"
                  type="tel"
                  maxLength={40}
                  defaultValue={edit?.phone}
                  required
                  onChange={() => setMatchReview(undefined)}
                />
              </Field>
              {customer ? (
                <>
                  <Field label="Correo (opcional)">
                    <input name="email" type="email" defaultValue={(edit as Customer)?.email ?? ''} />
                  </Field>
                  <Field
                    label="Dirección habitual"
                    hint="Opcional. Las direcciones con coordenadas se agregan en el directorio."
                  >
                    <input name="address" defaultValue={(edit as Customer)?.address} maxLength={1000} />
                  </Field>
                </>
              ) : (
                <>
                  <Field label="Disponibilidad">
                    <select name="status" defaultValue={(edit as Courier)?.status ?? 'OffDuty'}>
                      {Object.entries(courierStatuses).map(([v, t]) => (
                        <option value={v} key={v}>
                          {t}
                        </option>
                      ))}
                    </select>
                  </Field>
                  <Field label="Capacidad de carga (kg)">
                    <input
                      name="capacityKg"
                      type="number"
                      min="0.1"
                      max="100"
                      step="0.1"
                      defaultValue={(edit as Courier)?.capacityKg ?? 5}
                      required
                    />
                  </Field>
                  <Field label="Pedidos simultáneos máximos">
                    <input
                      name="maxConcurrentOrders"
                      type="number"
                      min="1"
                      max="20"
                      defaultValue={(edit as Courier)?.maxConcurrentOrders ?? 1}
                      required
                    />
                  </Field>
                  <Field label="Restricciones">
                    <input
                      name="restrictions"
                      maxLength={1000}
                      defaultValue={(edit as Courier)?.restrictions}
                    />
                  </Field>
                </>
              )}
            </div>
            {customer && (
              <>
                {edit && <Check name="active" label="Cliente activo" checked={(edit as Customer).active} />}
                {!edit && matchReview && (
                  <section className="panel" aria-label="Posibles clientes duplicados">
                    <h3>Coincidencias por nombre o teléfono</h3>
                    <ul>
                      {matchReview.items.map((entry) => (
                        <li key={entry.id}>
                          <button type="button" className="text-button" onClick={() => setDirectory(entry)}>
                            {entry.name} · {entry.phone} · {entry.active ? 'Activo' : 'Inactivo'}
                          </button>
                        </li>
                      ))}
                    </ul>
                    <Check
                      name="similarReviewed"
                      label="Revisé las coincidencias y necesito crear otra ficha"
                    />
                  </section>
                )}
              </>
            )}
          </Form>
        </Modal>
      )}
      {directory && customer && (
        <Modal title="Directorio e historial del cliente" onClose={() => setDirectory(null)}>
          <CustomerDirectory
            customer={directory}
            revision={revision}
            refresh={refresh}
            canOperate={canOperate}
            onOrder={(id) => {
              setDirectory(null);
              window.dispatchEvent(new CustomEvent('open-order', { detail: id }));
            }}
          />
        </Modal>
      )}
      {!customer && courierHistory && (
        <CourierHistory courier={courierHistory} onClose={() => setCourierHistory(null)} />
      )}
    </>
  );
}
export function Availability({ revision, refresh, canOperate }: PageProps) {
  const slots = useData<Slot[]>('/availability', revision),
    couriers = useData<Courier[]>('/couriers', revision);
  const [open, setOpen] = useState(false);
  const [recurring, setRecurring] = useState(false);
  const [selectedSlot, setSelectedSlot] = useState<Slot | null>(null);
  return (
    <>
      <div className="section-toolbar">
        <p className="muted">Cada confirmación debe caber dentro de un horario de trabajo, sin bloqueos.</p>
        {canOperate && (
          <div className="toolbar-actions">
            <button className="primary" onClick={() => setOpen(true)}>
              + Horario o bloqueo
            </button>
            <button onClick={() => setRecurring(true)}>Crear horario recurrente</button>
          </div>
        )}
      </div>
      <ErrorBox message={slots.error || couriers.error} />
      <section className="panel">
        {slots.loading && !slots.data ? (
          <Loading />
        ) : slots.data?.length ? (
          <Table headers={['Repartidor', 'Inicio', 'Fin', 'Tipo', 'Descripción', 'Estado', '']}>
            {slots.data.map((x) => (
              <tr key={x.id}>
                <td><strong>{couriers.data?.find((c) => c.id === x.courierId)?.name ?? '—'}</strong></td>
                <td>{date(x.start)}</td>
                <td>{date(x.end)}</td>
                <td>
                  <span className={`badge ${x.blocked ? 'status-Incident' : ''}`}>
                    {x.blocked ? 'Bloqueo / descanso' : 'Horario de trabajo'}
                  </span>
                </td>
                <td>{x.note}</td>
                <td>{x.active ? 'Vigente' : `Cancelado · ${x.changeReason}`}</td>
                <td>
                  {canOperate && x.active && (
                    <button onClick={() => setSelectedSlot(x)}>Editar / cancelar</button>
                  )}
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>Agrega horarios explícitos antes de confirmar servicios.</Empty>
        )}
      </section>
      {open && (
        <Modal title="Horario o bloqueo de capacidad" onClose={() => setOpen(false)}>
          <Form
            onDone={() => {
              setOpen(false);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                '/availability',
                {
                  courierId: val(f, 'courierId'),
                  start: utc(val(f, 'start')),
                  end: utc(val(f, 'end')),
                  blocked: check(f, 'blocked'),
                  note: val(f, 'note'),
                },
                'POST',
                key,
              )
            }
          >
            <Field label="Repartidor">
              <select name="courierId" required>
                <option value="">Seleccionar…</option>
                {couriers.data?.map((c) => (
                  <option value={c.id} key={c.id}>
                    {c.name}
                  </option>
                ))}
              </select>
            </Field>
            <div className="form-grid">
              <Field label="Inicio · hora de El Salvador">
                <input type="datetime-local" name="start" required />
              </Field>
              <Field label="Fin · hora de El Salvador">
                <input type="datetime-local" name="end" required />
              </Field>
            </div>
            <Check name="blocked" label="Bloquear capacidad (descanso, mantenimiento o reserva externa)" />
            <Field label="Descripción">
              <input name="note" maxLength={1000} required />
            </Field>
            <p className="fine">
              Los registros conservan historial. Un bloqueo no puede solaparse con servicios confirmados.
            </p>
          </Form>
        </Modal>
      )}
      {recurring && (
        <Modal title="Crear serie de horario o descanso" onClose={() => setRecurring(false)}>
          <Form
            label="Guardar serie"
            onDone={() => {
              setRecurring(false);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                '/availability/recurring',
                {
                  courierId: val(f, 'courierId'),
                  from: val(f, 'from'),
                  through: val(f, 'through'),
                  days: Array.from({ length: 7 }, (_, i) => i).filter((i) => f.get(`day-${i}`) === 'on'),
                  start: val(f, 'start'),
                  end: val(f, 'end'),
                  blocked: check(f, 'blocked'),
                  note: val(f, 'note'),
                },
                'POST',
                key,
              )
            }
          >
            <Field label="Repartidor">
              <select name="courierId" required defaultValue="">
                <option value="">Seleccionar…</option>
                {couriers.data?.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name}
                  </option>
                ))}
              </select>
            </Field>
            <div className="form-grid">
              <Field label="Desde · fecha local">
                <input name="from" type="date" required />
              </Field>
              <Field label="Hasta · máximo 90 días">
                <input name="through" type="date" required />
              </Field>
              <Field label="Inicio · hora El Salvador">
                <input name="start" type="time" required />
              </Field>
              <Field label="Fin · El Salvador (menor significa día siguiente)">
                <input name="end" type="time" required />
              </Field>
            </div>
            <div className="form-grid">
              {['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado'].map((d, i) => (
                <Check key={i} name={`day-${i}`} label={d} />
              ))}
            </div>
            <Check name="blocked" label="Crear bloqueos/descansos recurrentes" />
            <Field label="Descripción">
              <input name="note" required maxLength={1000} />
            </Field>
            <p className="fine">
              Genera intervalos locales para un máximo de 90 días, dentro de los próximos 180. Cada fecha
              conserva su instante UTC y puede editarse/cancelarse individualmente.
            </p>
          </Form>
        </Modal>
      )}
      {selectedSlot && (
        <Modal title="Editar o cancelar intervalo" onClose={() => setSelectedSlot(null)}>
          <Form
            label="Guardar cambio de disponibilidad"
            onDone={() => {
              setSelectedSlot(null);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/availability/${selectedSlot.id}`,
                {
                  version: selectedSlot.version,
                  start: utc(val(f, 'start')),
                  end: utc(val(f, 'end')),
                  blocked: check(f, 'blocked'),
                  note: val(f, 'note'),
                  active: check(f, 'active'),
                  reason: val(f, 'reason'),
                },
                'PUT',
                key,
              )
            }
          >
            <Field label="Repartidor">
              <input
                value={couriers.data?.find((c) => c.id === selectedSlot.courierId)?.name ?? '—'}
                readOnly
              />
            </Field>
            <div className="form-grid">
              <Field label="Inicio · El Salvador">
                <input
                  name="start"
                  type="datetime-local"
                  required
                  defaultValue={localInput(selectedSlot.start)}
                />
              </Field>
              <Field label="Fin · El Salvador">
                <input
                  name="end"
                  type="datetime-local"
                  required
                  defaultValue={localInput(selectedSlot.end)}
                />
              </Field>
            </div>
            <Check name="blocked" label="Bloqueo o descanso" checked={selectedSlot.blocked} />
            <Check name="active" label="Intervalo vigente" checked={selectedSlot.active} />
            <Field label="Descripción">
              <input name="note" required maxLength={1000} defaultValue={selectedSlot.note} />
            </Field>
            <Field label="Motivo del cambio o cancelación">
              <input name="reason" required maxLength={1000} />
            </Field>
          </Form>
        </Modal>
      )}
    </>
  );
}
type RuleKind =
  | 'usd'
  | 'usdPerKm'
  | 'usdPerMinute'
  | 'km'
  | 'minutes'
  | 'meters'
  | 'seconds'
  | 'mps'
  | 'kg'
  | 'cm'
  | 'tax';
interface RuleMeta {
  key: TariffRuleKey;
  label: string;
  kind: RuleKind;
  inputUnit: string;
  step: string;
  min?: number;
  max?: number;
  hint?: string;
}
interface RuleSection {
  title: string;
  description: string;
  rules: RuleMeta[];
}
const commercialRules: RuleMeta[] = [
  { key: 'includedKm', label: 'Km incluidos en la tarifa base de entrega', kind: 'km', inputUnit: 'km', step: '0.01', min: 0 },
  { key: 'pickupIncludedKm', label: 'Km incluidos hasta la recolección', kind: 'km', inputUnit: 'km', step: '0.01', min: 0 },
  { key: 'pickupPerKm', label: 'Km adicionales hasta la recolección', kind: 'usdPerKm', inputUnit: 'USD/km', step: '0.01', min: 0 },
  { key: 'freeWaitMinutes', label: 'Espera sin recargo', kind: 'minutes', inputUnit: 'min', step: '1', min: 0 },
  { key: 'waitPerMinute', label: 'Espera adicional', kind: 'usdPerMinute', inputUnit: 'USD/min', step: '0.01', min: 0 },
  { key: 'mediumFee', label: 'Recargo por paquete mediano', kind: 'usd', inputUnit: 'USD', step: '0.01', min: 0 },
  { key: 'largeFee', label: 'Recargo por paquete grande', kind: 'usd', inputUnit: 'USD', step: '0.01', min: 0 },
  { key: 'returnPerKm', label: 'Retorno interdepartamental imputable', kind: 'usdPerKm', inputUnit: 'USD/km', step: '0.01', min: 0 },
  { key: 'returnThresholdKm', label: 'Umbral de entrega que habilita retorno', kind: 'km', inputUnit: 'km', step: '0.01', min: 0 },
  { key: 'holidayFee', label: 'Recargo por día festivo declarado por el operador', kind: 'usd', inputUnit: 'USD', step: '0.01', min: 0 },
  { key: 'nightFee', label: 'Recargo nocturno 21:00–06:00 (no aplica a Emergencia)', kind: 'usd', inputUnit: 'USD', step: '0.01', min: 0 },
  {
    key: 'taxRate',
    label: 'Tasa de impuesto configurada sobre el subtotal',
    kind: 'tax',
    inputUnit: 'decimal 0–1',
    step: '0.01',
    min: 0,
    max: 1,
    hint: 'La tasa 0 no significa exención ni cumplimiento fiscal; requiere validación contable y tributaria.',
  },
];
const cargoLimitRules: RuleMeta[] = [
  { key: 'maxDeclaredValue', label: 'Valor declarado máximo por envío', kind: 'usd', inputUnit: 'USD', step: '0.01', min: 0.01 },
  { key: 'maxAccumulatedValue', label: 'Valor declarado máximo acumulado por repartidor', kind: 'usd', inputUnit: 'USD', step: '0.01', min: 0.01 },
  { key: 'maxWeightKg', label: 'Peso máximo por envío', kind: 'kg', inputUnit: 'kg', step: '0.01', min: 0.01 },
  { key: 'maxLengthCm', label: 'Largo máximo por envío', kind: 'cm', inputUnit: 'cm', step: '0.01', min: 0.01 },
  { key: 'maxWidthCm', label: 'Ancho máximo por envío', kind: 'cm', inputUnit: 'cm', step: '0.01', min: 0.01 },
  { key: 'maxHeightCm', label: 'Alto máximo por envío', kind: 'cm', inputUnit: 'cm', step: '0.01', min: 0.01 },
];
const operationalRules: RuleMeta[] = [
  { key: 'quoteValidityMinutes', label: 'Validez de la cotización', kind: 'minutes', inputUnit: 'min (1–1440)', step: '1', min: 1, max: 1440 },
  { key: 'dayEtaMarginMinutes', label: 'Margen ETA diurno', kind: 'minutes', inputUnit: 'min', step: '1', min: 0 },
  { key: 'nightEtaMarginMinutes', label: 'Margen ETA nocturno', kind: 'minutes', inputUnit: 'min', step: '1', min: 0 },
  { key: 'stopMinutes', label: 'Detención', kind: 'minutes', inputUnit: 'min', step: '1', min: 1 },
  { key: 'prolongedStopMinutes', label: 'Detención prolongada', kind: 'minutes', inputUnit: 'min', step: '1', min: 1 },
  { key: 'deviationMeters', label: 'Desvío sostenido permitido', kind: 'meters', inputUnit: 'm', step: '1', min: 1 },
  { key: 'approachMeters', label: 'Radio de aproximación', kind: 'meters', inputUnit: 'm', step: '1', min: 1 },
  { key: 'locationLossMinutes', label: 'Pérdida de ubicación', kind: 'minutes', inputUnit: 'min', step: '1', min: 1 },
  { key: 'maxGpsAccuracyMeters', label: 'Precisión GPS máxima aceptada', kind: 'meters', inputUnit: 'm (1–200)', step: '1', min: 1, max: 200 },
  { key: 'stationaryRadiusMeters', label: 'Radio de inmovilidad', kind: 'meters', inputUnit: 'm (1–200)', step: '1', min: 1, max: 200 },
  { key: 'movementSpeedMetersPerSecond', label: 'Velocidad mínima de movimiento', kind: 'mps', inputUnit: 'm/s', step: '0.01', min: 0.01, max: 10 },
  { key: 'sustainedDeviationSeconds', label: 'Duración mínima del desvío sostenido', kind: 'seconds', inputUnit: 's (10–600)', step: '1', min: 10, max: 600 },
  { key: 'maxGpsGapSeconds', label: 'Intervalo máximo entre muestras GPS continuas', kind: 'seconds', inputUnit: 's (5–120)', step: '1', min: 5, max: 120 },
];
const ruleSections: RuleSection[] = [
  {
    title: 'Precios y recargos comerciales',
    description: 'Montos en USD y unidades explícitas. Son valores configurables de la versión, no constantes del sistema.',
    rules: commercialRules,
  },
  {
    title: 'Límites de mercancía',
    description: 'Condiciones provisionales para aceptar un envío; no son tarifas ni recargos.',
    rules: cargoLimitRules,
  },
  {
    title: 'Parámetros operativos y GPS',
    description: 'Umbrales de ventanas, detecciones y evidencias; no son precios.',
    rules: operationalRules,
  },
];
const allRules = ruleSections.flatMap((section) => section.rules);
const tariffStatusLabels: Record<string, string> = {
  Draft: 'Borrador · no publicada',
  Scheduled: 'Programada · vigencia futura',
  Active: 'Vigente',
  Superseded: 'Histórica · sustituida',
};
const numberFormat = new Intl.NumberFormat('es-SV', { maximumFractionDigits: 4 });
const tariffStatusClass = (status: string) => `badge tariff-${status.toLowerCase()}`;
function formatRuleValue(rule: RuleMeta, value: number) {
  switch (rule.kind) {
    case 'usd':
      return money(value);
    case 'usdPerKm':
      return `${money(value)}/km`;
    case 'usdPerMinute':
      return `${money(value)}/min`;
    case 'km':
      return `${numberFormat.format(value)} km`;
    case 'minutes':
      return `${numberFormat.format(value)} min`;
    case 'meters':
      return `${numberFormat.format(value)} m`;
    case 'seconds':
      return `${numberFormat.format(value)} s`;
    case 'mps':
      return `${numberFormat.format(value)} m/s`;
    case 'kg':
      return `${numberFormat.format(value)} kg`;
    case 'cm':
      return `${numberFormat.format(value)} cm`;
    case 'tax':
      return `${numberFormat.format(value)} (${numberFormat.format(value * 100)} % configurado)`;
  }
}
function RuleGrid({ rules, values }: { rules: RuleMeta[]; values: TariffRules }) {
  return (
    <div className="definition-grid">
      {rules.map((rule) => (
        <div key={rule.key}>
          <span>{rule.label}</span>
          <strong>{formatRuleValue(rule, values[rule.key])}</strong>
        </div>
      ))}
    </div>
  );
}
function PricingGuide({ rules }: { rules: TariffRules }) {
  const taxPercent = numberFormat.format(rules.taxRate * 100);
  return (
    <section className="panel">
      <h2>Cómo se calcula el precio</h2>
      <div className="pricing-guide">
        <p>
          <strong>Tarifa base.</strong> Depende de la modalidad (ver tabla superior) e incluye{' '}
          {formatRuleValue(commercialRules[0], rules.includedKm)} de entrega,{' '}
          {formatRuleValue(commercialRules[1], rules.pickupIncludedKm)} hasta la recolección y{' '}
          {formatRuleValue(commercialRules[3], rules.freeWaitMinutes)} de espera sin recargo. No incluye recargos
          adicionales ni impuesto.
        </p>
        <p>
          <strong>Km adicionales.</strong> Los km de entrega que excedan los incluidos se cobran a la tarifa por
          km de la modalidad. Los km hasta la recolección que excedan los incluidos se cobran a{' '}
          {formatRuleValue(commercialRules[2], rules.pickupPerKm)}.
        </p>
        <p>
          <strong>Espera.</strong> Cada minuto adicional sobre los {rules.freeWaitMinutes} min incluidos se cobra a{' '}
          {formatRuleValue(commercialRules[4], rules.waitPerMinute)}.
        </p>
        <p>
          <strong>Tamaño.</strong> El paquete pequeño no tiene recargo; el mediano suma{' '}
          {formatRuleValue(commercialRules[5], rules.mediumFee)} y el grande{' '}
          {formatRuleValue(commercialRules[6], rules.largeFee)} por envío.
        </p>
        <p>
          <strong>Retorno.</strong> Solo aplica cuando el servicio se marca interdepartamental y la entrega supera{' '}
          {formatRuleValue(commercialRules[8], rules.returnThresholdKm)}. Se cobra{' '}
          {formatRuleValue(commercialRules[7], rules.returnPerKm)} sobre los km de retorno imputables, limitados
          por el excedente sobre ese umbral.
        </p>
        <p>
          <strong>Festivo y nocturno.</strong> El recargo festivo de{' '}
          {formatRuleValue(commercialRules[9], rules.holidayFee)} se aplica cuando el operador declara día
          festivo. El recargo nocturno de {formatRuleValue(commercialRules[10], rules.nightFee)} se aplica si el
          inicio está entre 21:00 y 06:00 hora de El Salvador; Emergencia 24/7 no acumula recargo nocturno.
        </p>
        <p>
          <strong>Impuesto.</strong> Se aplica la tasa configurada de {numberFormat.format(rules.taxRate)} (
          {taxPercent} %) sobre el subtotal, redondeado a dos decimales. Una tasa 0 % no significa exención ni
          cumplimiento fiscal; requiere revisión contable y tributaria.
        </p>
        <p>
          <strong>Validez y fijación.</strong> La cotización es válida por {rules.quoteValidityMinutes} min desde
          su emisión. El precio queda fijado en la cotización guardada y no se recalcula si después cambia el
          tarifario; una vez aceptado no se agregan cobros posteriores.
        </p>
      </div>
    </section>
  );
}
function PublicationFacts({ publication }: { publication: TariffPublication }) {
  return (
    <dl className="trace-list">
      <dt>Publicada por</dt>
      <dd>
        {publication.publishedBy} · registrada el {date(publication.createdAt)}
      </dd>
      <dt>Vigencia desde · hora de El Salvador</dt>
      <dd>{date(publication.effectiveFrom)}</dd>
      <dt>Motivo de publicación</dt>
      <dd>{publication.reason}</dd>
      <dt>Referencia de revisión</dt>
      <dd>{publication.reviewReference ?? 'No proporcionada'}</dd>
      <dt>Referencia de aprobación</dt>
      <dd>{publication.approvalReference ?? 'No proporcionada'}</dd>
    </dl>
  );
}
export function Tariffs({ revision, refresh, isAdmin }: PageProps) {
  const { data, error, loading } = useData<Tariff[]>('/tariffs', revision);
  const [open, setOpen] = useState(false);
  const [publishOpen, setPublishOpen] = useState(false);
  const [selected, setSelected] = useState('');
  const current = data?.find((t) => t.id === selected) ?? data?.find((t) => t.isActive) ?? data?.[0];
  return (
    <>
      <div className="section-toolbar">
        <select
          aria-label="Versión de tarifas"
          value={current?.id ?? ''}
          onChange={(e) => setSelected(e.target.value)}
        >
          {data?.map((t) => (
            <option value={t.id} key={t.id}>
              {t.name} · {tariffStatusLabels[t.status] ?? t.status}
            </option>
          ))}
        </select>
        {isAdmin && current && (
          <div className="toolbar-actions">
            {current.status === 'Draft' && (
              <button className="primary" onClick={() => setPublishOpen(true)}>
                Publicar versión
              </button>
            )}
            <button className={current.status === 'Draft' ? '' : 'primary'} onClick={() => setOpen(true)}>
              + Nueva versión
            </button>
          </div>
        )}
      </div>
      <div className="alert warning" role="note">
        <strong>Borrador operativo.</strong> Tarifas, recargos, impuestos y límites son configurables y están
        pendientes de validación comercial, contable y jurídica. Publicar una versión en el sistema no sustituye
        aprobación humana ni validación profesional. La tasa de impuesto configurada en 0 no significa exención.
      </div>
      <ErrorBox message={error} />
      {loading && !data && <Loading />}
      {current && (
        <>
          <section className="panel">
            <div className="panel-heading">
              <h2>{current.name}</h2>
              <span className={tariffStatusClass(current.status)}>
                {tariffStatusLabels[current.status] ?? current.status}
              </span>
            </div>
            <dl className="trace-list">
              <dt>Versión</dt>
              <dd>{current.version}</dd>
              <dt>Creada por</dt>
              <dd>
                {current.createdBy || 'No registrado'} · {date(current.createdAt)}
              </dd>
              <dt>Motivo de creación</dt>
              <dd>{current.reason || 'No registrado'}</dd>
            </dl>
            {current.publication ? (
              <>
                <PublicationFacts publication={current.publication} />
                <p className="fine">
                  {current.status === 'Active'
                    ? 'Vigente para nuevas cotizaciones. Una publicación programada con vigencia posterior la sustituirá cuando llegue esa fecha.'
                    : current.status === 'Scheduled'
                      ? 'Aún no se usa para nuevas cotizaciones; entrará en vigencia en la fecha indicada.'
                      : 'Se conserva para trazabilidad y para las cotizaciones y pedidos históricos que la referencian.'}
                </p>
                <p className="fine">
                  Las referencias de revisión y aprobación se registran tal como fueron proporcionadas; no
                  equivalen a validación jurídica, contable o tributaria.
                </p>
              </>
            ) : (
              <p className="fine">
                Sin publicar: este borrador no se usa para nuevas cotizaciones hasta que se publique
                explícitamente con su vigencia.
              </p>
            )}
          </section>
          <section className="panel">
            <div className="panel-heading">
              <h2>Tarifas comerciales por modalidad</h2>
              <span className="muted">Montos en USD</span>
            </div>
            <Table headers={['Modalidad', 'Tarifa base (USD)', 'Km adicional (USD/km)']}>
              {(Object.keys(modes) as Mode[]).map((mode) => {
                const price = current.rules.modes[mode];
                return (
                  <tr key={mode}>
                    <td><ModeBadge mode={mode} /></td>
                    <td className="amount">{money(price.base)}</td>
                    <td className="amount">{money(price.perKm)}</td>
                  </tr>
                );
              })}
            </Table>
          </section>
          <section className="panel">
            <div className="panel-heading">
              <h2>Recargos, distancias y condiciones comerciales</h2>
              <span className="muted">Valores configurables · USD</span>
            </div>
            <RuleGrid rules={commercialRules} values={current.rules} />
            <p className="fine">
              La tasa de impuesto configurada en 0 no significa exención ni cumplimiento fiscal. Los precios y
              recargos requieren validación comercial y contable antes de publicarse como aprobados.
            </p>
          </section>
          <PricingGuide rules={current.rules} />
          <section className="panel">
            <div className="panel-heading">
              <h2>Límites de mercancía</h2>
              <span className="muted">Condiciones provisionales</span>
            </div>
            <RuleGrid rules={cargoLimitRules} values={current.rules} />
            <p className="fine">
              Estos límites controlan qué mercancía puede aceptarse; no son tarifas ni recargos. Son
              provisionales y no sustituyen la definición legal de mercancías excluidas.
            </p>
          </section>
          <section className="panel">
            <div className="panel-heading">
              <h2>Parámetros operativos y GPS</h2>
              <span className="muted">No son precios</span>
            </div>
            <RuleGrid rules={operationalRules} values={current.rules} />
            <p className="fine">
              Los detectores GPS y ventanas usan la versión de parámetros conservada en el pedido aceptado.
              Estos valores no modifican cotizaciones ni pedidos existentes.
            </p>
          </section>
          <section className="panel">
            <div className="panel-heading">
              <h2>Historial de versiones</h2>
              <span className="muted">{data?.length ?? 0} versiones</span>
            </div>
            <Table headers={['Versión', 'Estado', 'Creada por', 'Publicación', 'Acciones']}>
              {data?.map((t) => (
                <tr key={t.id}>
                  <td>
                    <strong>{t.name}</strong>
                    <small>Motivo: {t.reason || 'No registrado'}</small>
                  </td>
                  <td>
                    <span className={tariffStatusClass(t.status)}>
                      {tariffStatusLabels[t.status] ?? t.status}
                    </span>
                  </td>
                  <td>
                    {t.createdBy || 'No registrado'}
                    <small>{date(t.createdAt)}</small>
                  </td>
                  <td>
                    {t.publication ? (
                      <>
                        {t.publication.publishedBy}
                        <small>
                          Vigencia desde {date(t.publication.effectiveFrom)} · Motivo: {t.publication.reason}
                          {t.publication.reviewReference
                            ? ` · Revisión: ${t.publication.reviewReference}`
                            : ''}
                          {t.publication.approvalReference
                            ? ` · Aprobación: ${t.publication.approvalReference}`
                            : ''}
                        </small>
                      </>
                    ) : (
                      <span className="muted">Sin publicar</span>
                    )}
                  </td>
                  <td>
                    <button
                      className="text-button"
                      disabled={t.id === current.id}
                      onClick={() => setSelected(t.id)}
                    >
                      {t.id === current.id ? 'Seleccionada' : 'Ver'}
                    </button>
                  </td>
                </tr>
              ))}
            </Table>
          </section>
        </>
      )}
      {open && current && (
        <Modal title="Crear nueva versión en borrador" onClose={() => setOpen(false)}>
          <Form
            label="Guardar borrador"
            onDone={() => {
              setOpen(false);
              refresh();
            }}
            onSubmit={async (f, key) => {
              const rules = {
                ...Object.fromEntries(allRules.map((rule) => [rule.key, num(f, rule.key)])),
                modes: Object.fromEntries(
                  (Object.keys(modes) as Mode[]).map((m) => [
                    m,
                    { base: num(f, `${m}.base`), perKm: num(f, `${m}.perKm`) },
                  ]),
                ),
              } as TariffRules;
              const created = await api<Tariff>(
                '/tariffs',
                { name: val(f, 'name'), reason: val(f, 'reason'), rules },
                'POST',
                key,
              );
              setSelected(created.id);
              return created;
            }}
          >
            <Field label="Nombre de la versión">
              <input name="name" required maxLength={120} />
            </Field>
            <Field label="Motivo de la nueva versión">
              <textarea name="reason" required maxLength={1000} />
            </Field>
            <p className="fine">
              Se guarda como borrador inactivo. No se usa para nuevas cotizaciones hasta publicarla
              explícitamente con su vigencia. Los precios y condiciones anteriores se conservan.
            </p>
            {ruleSections.map((section) => (
              <div key={section.title}>
                <h3>{section.title}</h3>
                <p className="fine">{section.description}</p>
                {section === ruleSections[0] && (
                  <div className="form-grid">
                    {(Object.keys(modes) as Mode[]).map((m) => (
                      <div key={m}>
                        <h4>{modes[m]}</h4>
                        <Field label="Tarifa base (USD)">
                          <input
                            name={`${m}.base`}
                            type="number"
                            min="0"
                            step="0.01"
                            defaultValue={current.rules.modes[m].base}
                            required
                          />
                        </Field>
                        <Field label="Km adicional (USD/km)">
                          <input
                            name={`${m}.perKm`}
                            type="number"
                            min="0"
                            step="0.01"
                            defaultValue={current.rules.modes[m].perKm}
                            required
                          />
                        </Field>
                      </div>
                    ))}
                  </div>
                )}
                <div className="form-grid">
                  {section.rules.map((rule) => (
                    <Field
                      label={`${rule.label} (${rule.inputUnit})`}
                      key={rule.key}
                      hint={rule.hint}
                    >
                      <input
                        name={rule.key}
                        type="number"
                        min={rule.min ?? 0}
                        max={rule.max}
                        step={rule.step}
                        defaultValue={current.rules[rule.key]}
                        required
                      />
                    </Field>
                  ))}
                </div>
              </div>
            ))}
          </Form>
        </Modal>
      )}
      {publishOpen && current && (
        <Modal title="Publicar versión de tarifas" onClose={() => setPublishOpen(false)}>
          <Form
            label="Publicar versión"
            onDone={() => {
              setPublishOpen(false);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/tariffs/${current.id}/publish`,
                {
                  effectiveFrom: utc(val(f, 'effectiveFrom')),
                  reason: val(f, 'reason'),
                  reviewReference: val(f, 'reviewReference') || null,
                  approvalReference: val(f, 'approvalReference') || null,
                },
                'POST',
                key,
              )
            }
          >
            <p className="fine">
              Publicar no modifica versiones anteriores ni cotizaciones guardadas. Si la vigencia es futura, la
              versión queda programada y no se usará hasta esa fecha.
            </p>
            <Field label="Vigencia desde · El Salvador">
              <input name="effectiveFrom" type="datetime-local" required defaultValue={localInput()} />
            </Field>
            <Field label="Motivo de publicación">
              <textarea name="reason" required maxLength={1000} />
            </Field>
            <Field label="Referencia de revisión (opcional)">
              <input name="reviewReference" maxLength={2000} />
            </Field>
            <Field label="Referencia de aprobación (opcional)">
              <input name="approvalReference" maxLength={2000} />
            </Field>
            <p className="fine">
              Las referencias se registran tal como se proporcionen; no equivalen a validación jurídica,
              contable o tributaria.
            </p>
          </Form>
        </Modal>
      )}
    </>
  );
}
export function Coverage({ revision, refresh, isAdmin }: PageProps) {
  const { data, error, loading } = useData<Zone[]>('/coverage', revision);
  const [edit, setEdit] = useState<Zone | null | undefined>();
  return (
    <>
      <div className="section-toolbar">
        <p className="muted">
          A · habitual &nbsp; B · metropolitana condicionada &nbsp; C · nacional extraordinaria
        </p>
        {isAdmin && (
          <button className="primary" onClick={() => setEdit(null)}>
            + Nueva zona
          </button>
        )}
      </div>
      <ErrorBox message={error} />
      <section className="panel">
        {loading && !data ? (
          <Loading />
        ) : data?.length ? (
          <Table headers={['Zona', 'Nivel', 'Horario', 'Modalidades', 'Estado', 'Acciones']}>
            {data.map((z) => (
              <tr key={z.id}>
                <td>
                  <strong>{z.name}</strong>
                  <small>{z.restrictions}</small>
                </td>
                <td>{z.level}</td>
                <td>
                  {z.startHour}:00 – {z.endHour}:00
                </td>
                <td><div className="record-badges">{z.modes.map((mode) => <ModeBadge key={mode} mode={mode} />)}</div></td>
                <td><span className={`badge${z.active ? ' tone-positive' : ''}`}>{z.active ? 'Activa' : 'Inactiva'}</span></td>
                <td>{isAdmin && <button onClick={() => setEdit(z)}>Editar</button>}</td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>
            Define polígonos reales de cobertura. No se han precargado límites geográficos supuestos.
          </Empty>
        )}
      </section>
      {edit !== undefined && (
        <Modal title={edit ? 'Editar zona' : 'Nueva zona de cobertura'} onClose={() => setEdit(undefined)}>
          <Form
            onDone={() => {
              setEdit(undefined);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/coverage${edit ? `/${edit.id}` : ''}`,
                {
                  name: val(f, 'name'),
                  level: val(f, 'level'),
                  coordinates: JSON.parse(val(f, 'coordinates')),
                  modes: Object.keys(modes).filter((m) => check(f, m)),
                  startHour: num(f, 'startHour'),
                  endHour: num(f, 'endHour'),
                  restrictions: val(f, 'restrictions'),
                  active: check(f, 'active'),
                  version: edit?.version ?? 0,
                },
                edit ? 'PUT' : 'POST',
                key,
              )
            }
          >
            <div className="form-grid">
              <Field label="Nombre">
                <input name="name" required defaultValue={edit?.name} />
              </Field>
              <Field label="Nivel">
                <select name="level" defaultValue={edit?.level ?? 'A'}>
                  <option>A</option>
                  <option>B</option>
                  <option>C</option>
                </select>
              </Field>
              <Field label="Hora de inicio (0–23)">
                <input
                  name="startHour"
                  type="number"
                  min="0"
                  max="23"
                  required
                  defaultValue={edit?.startHour ?? 0}
                />
              </Field>
              <Field label="Hora de fin (0–24)">
                <input
                  name="endHour"
                  type="number"
                  min="0"
                  max="24"
                  required
                  defaultValue={edit?.endHour ?? 24}
                />
              </Field>
            </div>
            <Field
              label="Polígono · pares [longitud, latitud]"
              hint="Introduce un arreglo JSON de coordenadas. Repite la primera al final para cerrar el polígono. Se valida con PostGIS."
            >
              <textarea
                name="coordinates"
                rows={5}
                className="mono"
                required
                defaultValue={edit ? JSON.stringify(edit.coordinates) : ''}
              />
            </Field>
            <div className="check-grid">
              {Object.entries(modes).map(([m, label]) => (
                <Check key={m} name={m} label={label} checked={edit?.modes.includes(m as Mode) ?? true} />
              ))}
            </div>
            <Field label="Restricciones y condiciones">
              <textarea name="restrictions" maxLength={1000} defaultValue={edit?.restrictions} />
            </Field>
            <Check name="active" label="Zona activa" checked={edit?.active ?? true} />
          </Form>
        </Modal>
      )}
    </>
  );
}
export function Finance({ revision, refresh, isAdmin }: PageProps) {
  const [reverse, setReverse] = useState<Ledger>();
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const range = new URLSearchParams();
  if (from) range.set('from', utc(`${from}T00:00`));
  if (to) range.set('to', utc(`${to}T23:59`));
  const { data, error, loading } = useData<Ledger[]>(`/ledger?${range}`, revision);
  const [open, setOpen] = useState(false);
  return (
    <>
      <div className="section-toolbar">
        <div className="filters">
          <Field label="Desde">
            <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
          </Field>
          <Field label="Hasta">
            <input type="date" value={to} onChange={(e) => setTo(e.target.value)} />
          </Field>
        </div>
        {isAdmin && (
          <button className="primary" onClick={() => setOpen(true)}>
            + Registrar movimiento
          </button>
        )}
      </div>
      <p className="fine">
        Ingresos, costos y reembolsos registrados. Este libro interno no emite comprobantes fiscales. Máximo
        1.000 movimientos por consulta.
      </p>
      <ErrorBox message={error} />
      <section className="panel">
        <div className="panel-heading"><h2>Libro de movimientos</h2></div>
        {loading && !data ? (
          <Loading />
        ) : data?.length ? (
          <Table headers={['Fecha', 'Tipo', 'Concepto', 'Importe', 'Pedido', '']}>
            {data.map((x) => (
              <tr key={x.id}>
                <td>{date(x.occurredAt)}</td>
                <td>{{ Income: 'Ingreso', Cost: 'Costo', Refund: 'Reembolso' }[x.kind]}</td>
                <td>{x.description}</td>
                <td className="amount">{money(x.signedAmount)}</td>
                <td className="mono">{x.orderId ?? 'General'}</td>
                <td>
                  {x.reversesEntryId
                    ? 'Reversión'
                    : x.reversed
                      ? 'Revertido'
                      : isAdmin && <button onClick={() => setReverse(x)}>Revertir</button>}
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty />
        )}
      </section>
      <Profitability range={range.toString()} revision={revision} />
      {reverse && (
        <Modal title="Revertir movimiento" onClose={() => setReverse(undefined)}>
          <p>
            {reverse.description} · {money(reverse.amount)}
          </p>
          <p className="fine">
            Se conservará el original y se registrará el importe opuesto en la fecha actual. Para sustituirlo,
            registra después un movimiento nuevo.
          </p>
          <Form
            label="Confirmar reversión"
            onDone={() => {
              setReverse(undefined);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(`/ledger/${reverse.id}/reverse`, { reason: val(f, 'reason') }, 'POST', key)
            }
          >
            <Field label="Motivo de reversión">
              <input name="reason" required maxLength={1000} />
            </Field>
          </Form>
        </Modal>
      )}
      {open && (
        <Modal title="Registrar movimiento financiero" onClose={() => setOpen(false)}>
          <Form
            onDone={() => {
              setOpen(false);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                '/ledger',
                {
                  kind: val(f, 'kind'),
                  amount: num(f, 'amount'),
                  description: val(f, 'description'),
                  orderId: val(f, 'orderId') || null,
                  occurredAt: utc(val(f, 'occurredAt')),
                },
                'POST',
                key,
              )
            }
          >
            <div className="form-grid">
              <Field label="Tipo">
                <select name="kind">
                  <option value="Income">Ingreso</option>
                  <option value="Cost">Costo</option>
                  <option value="Refund">Reembolso</option>
                </select>
              </Field>
              <Field label="Importe USD">
                <input name="amount" type="number" min="0.01" max="1000000" step="0.01" required />
              </Field>
              <Field label="Fecha y hora · El Salvador">
                <input name="occurredAt" type="datetime-local" defaultValue={localInput()} required />
              </Field>
              <Field label="ID del pedido (opcional)">
                <input name="orderId" />
              </Field>
            </div>
            <Field label="Concepto y comprobante de referencia">
              <input name="description" required maxLength={1000} />
            </Field>
            <p className="fine">Registro inmutable. Verifica el importe antes de guardar.</p>
          </Form>
        </Modal>
      )}
    </>
  );
}
export function Audit({ revision }: PageProps) {
  const { data, error, loading } = useData<
    {
      id: string;
      createdAt: string;
      actor: string;
      entityType: string;
      entityId: string;
      action: string;
      changesJson: string;
    }[]
  >('/audit', revision);
  return (
    <>
      <p className="fine">
        Últimos 200 cambios. Acceso exclusivo de administración. Las versiones originales se conservan.
      </p>
      <ErrorBox message={error} />
      <section className="panel">
        {loading && !data ? (
          <Loading />
        ) : data?.length ? (
          <Table headers={['Fecha', 'Actor', 'Registro', 'Cambio', 'Detalle']}>
            {data.map((x) => (
              <tr key={x.id}>
                <td>{date(x.createdAt)}</td>
                <td>{x.actor}</td>
                <td>
                  {x.entityType}
                  <small className="mono">{x.entityId}</small>
                </td>
                <td>
                  {x.action === 'Added' ? 'Creación' : x.action === 'Modified' ? 'Modificación' : x.action}
                </td>
                <td>
                  <details>
                    <summary>Ver cambios</summary>
                    <pre>{JSON.stringify(JSON.parse(x.changesJson), null, 2)}</pre>
                  </details>
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty />
        )}
      </section>
    </>
  );
}
export function Users({ revision, refresh, user }: { revision: number; refresh: () => void; user: User }) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [edit, setEdit] = useState<InternalUser>();
  const query = new URLSearchParams({ page: String(page), q: search }).toString();
  const { data, error, loading } = useData<{
    total: number;
    page: number;
    items: InternalUser[];
  }>(`/users?${query}`, revision);
  return (
    <>
      <ErrorBox message={error} />
      <div>
        <section className="panel">
          <div className="section-toolbar">
            <h2>Accesos internos</h2>
            <input
              className="search"
              aria-label="Buscar acceso por correo"
              placeholder="Buscar por correo…"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value);
                setPage(1);
              }}
            />
          </div>
          <p className="muted">Los cambios de rol y las bajas invalidan las sesiones del acceso afectado.</p>
          {loading && !data ? (
            <Loading />
          ) : data?.items.length ? (
            <Table headers={['Correo', 'Rol', 'Estado', 'Acciones']}>
              {data.items.map((x) => (
                <tr key={x.id}>
                  <td><strong>{x.email}</strong></td>
                  <td>
                    {{ Admin: 'Administrador', Dispatcher: 'Operador', Reader: 'Consulta' }[x.role] ?? x.role}
                  </td>
                  <td>
                    <span className={`badge${x.active ? ' tone-positive' : ''}`}>{x.active ? 'Activo' : 'Desactivado'}</span>
                    {x.temporarilyLockedUntil && (
                      <small>Bloqueo temporal · {date(x.temporarilyLockedUntil)}</small>
                    )}
                  </td>
                  <td>
                    <button disabled={x.id === user.id} onClick={() => setEdit(x)}>
                      Administrar acceso
                    </button>
                  </td>
                </tr>
              ))}
            </Table>
          ) : (
            !loading && <Empty>No hay accesos que coincidan con la búsqueda.</Empty>
          )}
          <div className="pagination">
            <span>
              {data?.total ?? 0} accesos · Página {page}
            </span>
            <div>
              <button disabled={page === 1} onClick={() => setPage((x) => x - 1)}>
                Anterior
              </button>
              <button disabled={page * 50 >= (data?.total ?? 0)} onClick={() => setPage((x) => x + 1)}>
                Siguiente
              </button>
            </div>
          </div>
        </section>
      </div>
      <section className="panel narrow">
        <h2>Crear acceso interno</h2>
        <p className="muted">
          Administrador: configuración y finanzas. Operador: pedidos y disponibilidad. Consulta: solo lectura.
        </p>
        <Form
          label="Crear usuario"
          onDone={refresh}
          onSubmit={(f, key) =>
            api(
              '/users',
              { email: val(f, 'email'), password: String(f.get('password')), role: val(f, 'role') },
              'POST',
              key,
            )
          }
        >
          <Field label="Correo">
            <input type="email" name="email" required autoComplete="off" />
          </Field>
          <Field
            label="Contraseña inicial"
            hint="Mínimo 12 caracteres, mayúscula, minúscula, número y símbolo."
          >
            <input
              type="password"
              name="password"
              minLength={12}
              maxLength={1024}
              required
              autoComplete="new-password"
            />
          </Field>
          <Field label="Rol">
            <select name="role">
              <option value="Reader">Consulta</option>
              <option value="Dispatcher">Operador</option>
              <option value="Admin">Administrador</option>
            </select>
          </Field>
        </Form>
      </section>
      {edit && (
        <Modal title="Administrar acceso" onClose={() => setEdit(undefined)}>
          <p>{edit.email}</p>
          <Form
            label="Guardar acceso"
            onDone={() => {
              setEdit(undefined);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/users/${edit.id}/access`,
                { concurrencyStamp: edit.concurrencyStamp, role: val(f, 'role'), active: check(f, 'active') },
                'PUT',
                key,
              )
            }
          >
            <Field label="Rol">
              <select name="role" defaultValue={edit.role}>
                <option value="Reader">Consulta</option>
                <option value="Dispatcher">Operador</option>
                <option value="Admin">Administrador</option>
              </select>
            </Field>
            <Field label="Acceso activo">
              <input type="checkbox" name="active" defaultChecked={edit.active} />
            </Field>
          </Form>
        </Modal>
      )}
    </>
  );
}
