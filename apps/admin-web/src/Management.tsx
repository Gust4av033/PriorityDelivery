import { useState } from 'react';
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
                  {customer
                    ? (x as Customer).business
                      ? 'Empresa'
                      : 'Persona'
                    : courierStatuses[(x as Courier).status]}
                </td>
                <td>
                  {customer
                    ? (x as Customer).active
                      ? 'Activo'
                      : 'Inactivo'
                    : `${(x as Courier).capacityKg} kg · ${(x as Courier).maxConcurrentOrders} pedido(s)`}
                </td>
                <td>
                  {canOperate && <button onClick={() => setEdit(x)}>Editar</button>}
                  {customer && (
                    <button onClick={() => setDirectory(x as Customer)}>Detalle e historial</button>
                  )}
                  {!customer && (
                    <button onClick={() => setCourierHistory(x as Courier)}>Servicios e historial</button>
                  )}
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
          onClose={() => setEdit(undefined)}
        >
          <Form
            onDone={() => {
              setEdit(undefined);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/${kind}${edit ? `/${edit.id}` : ''}`,
                customer
                  ? {
                      name: val(f, 'name'),
                      phone: val(f, 'phone'),
                      email: val(f, 'email') || null,
                      address: val(f, 'address'),
                      business: check(f, 'business'),
                      active: check(f, 'active'),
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
              )
            }
          >
            <div className="form-grid">
              <Field label="Nombre">
                <input name="name" defaultValue={edit?.name} maxLength={160} required />
              </Field>
              <Field label="Teléfono">
                <input name="phone" type="tel" maxLength={40} defaultValue={edit?.phone} required />
              </Field>
              {customer ? (
                <>
                  <Field label="Correo (opcional)">
                    <input name="email" type="email" defaultValue={(edit as Customer)?.email ?? ''} />
                  </Field>
                  <Field label="Dirección habitual">
                    <input
                      name="address"
                      defaultValue={(edit as Customer)?.address}
                      required
                      maxLength={1000}
                    />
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
                <Check name="business" label="Cuenta empresarial" checked={(edit as Customer)?.business} />
                <Check name="active" label="Cliente activo" checked={(edit as Customer)?.active ?? true} />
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
            isAdmin={false}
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
          <div>
            <button className="primary" onClick={() => setOpen(true)}>
              + Horario o bloqueo
            </button>{' '}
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
                <td>{couriers.data?.find((c) => c.id === x.courierId)?.name ?? '—'}</td>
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
const ruleLabels: Record<string, string> = {
  includedKm: 'Km de entrega incluidos',
  pickupIncludedKm: 'Km de recolección incluidos',
  pickupPerKm: 'Recolección adicional / km',
  freeWaitMinutes: 'Minutos de espera gratuitos',
  waitPerMinute: 'Espera adicional / minuto',
  mediumFee: 'Paquete mediano',
  largeFee: 'Paquete grande',
  returnPerKm: 'Retorno imputable / km',
  returnThresholdKm: 'Umbral de entrega para retorno (km)',
  holidayFee: 'Recargo festivo',
  nightFee: 'Recargo nocturno (excepto Emergencia)',
  taxRate: 'Tasa impositiva decimal (0–1)',
  dayEtaMarginMinutes: 'Margen ETA diurno (min)',
  nightEtaMarginMinutes: 'Margen ETA nocturno (min)',
  maxDeclaredValue: 'Valor máximo por envío',
  maxAccumulatedValue: 'Valor máximo acumulado',
  maxWeightKg: 'Peso máximo (kg)',
  maxLengthCm: 'Largo máximo (cm)',
  maxWidthCm: 'Ancho máximo (cm)',
  maxHeightCm: 'Alto máximo (cm)',
  quoteValidityMinutes: 'Validez de cotización (min)',
  stopMinutes: 'Detención (min)',
  prolongedStopMinutes: 'Detención prolongada (min)',
  deviationMeters: 'Desvío sostenido (m)',
  approachMeters: 'Aproximación (m)',
  locationLossMinutes: 'Pérdida de ubicación (min)',
  maxGpsAccuracyMeters: 'Precisión GPS máxima (m)',
  stationaryRadiusMeters: 'Radio de inmovilidad (m)',
  movementSpeedMetersPerSecond: 'Velocidad de movimiento (m/s)',
  sustainedDeviationSeconds: 'Duración mínima del desvío (s)',
  maxGpsGapSeconds: 'Intervalo máximo entre muestras continuas (s)',
};
export function Tariffs({ revision, refresh, isAdmin }: PageProps) {
  const { data, error, loading } = useData<Tariff[]>('/tariffs', revision);
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useState('');
  const current = data?.find((t) => t.id === selected) ?? data?.[0];
  return (
    <>
      <div className="section-toolbar">
        <select
          aria-label="Versión de tarifas"
          value={current?.id ?? ''}
          onChange={(e) => setSelected(e.target.value)}
        >
          {data?.map((t, i) => (
            <option value={t.id} key={t.id}>
              {t.name}
              {i === 0 ? ' · Vigente' : ''}
            </option>
          ))}
        </select>
        {isAdmin && current && (
          <button className="primary" onClick={() => setOpen(true)}>
            + Nueva versión
          </button>
        )}
      </div>
      <ErrorBox message={error} />
      {loading && !data && <Loading />}
      {current && (
        <>
          <section className="panel">
            <div className="panel-heading">
              <h2>{current.name}</h2>
              <span className="muted">{date(current.createdAt)}</span>
            </div>
            <Table headers={['Modalidad', 'Tarifa base', 'Km adicional']}>
              {Object.entries(current.rules.modes as Record<Mode, { base: number; perKm: number }>).map(
                ([m, p]) => (
                  <tr key={m}>
                    <td>{modes[m as Mode]}</td>
                    <td>{money(p.base)}</td>
                    <td>{money(p.perKm)}</td>
                  </tr>
                ),
              )}
            </Table>
          </section>
          <section className="panel">
            <h2>Parámetros operativos</h2>
            <div className="definition-grid">
              {Object.entries(current.rules)
                .filter(([k]) => k !== 'modes')
                .map(([k, v]) => (
                  <div key={k}>
                    <span>{ruleLabels[k] ?? k}</span>
                    <strong>{String(v)}</strong>
                  </div>
                ))}
            </div>
            <p className="fine">
              USD. Los límites de mercancía son provisionales. Los detectores GPS usan la versión de
              parámetros conservada en el pedido aceptado.
            </p>
          </section>
        </>
      )}
      {open && current && (
        <Modal title="Publicar una nueva versión de tarifas" onClose={() => setOpen(false)}>
          <Form
            label="Crear versión"
            onDone={() => {
              setOpen(false);
              setSelected('');
              refresh();
            }}
            onSubmit={(f, key) => {
              const rules = Object.fromEntries(
                Object.keys(current.rules)
                  .filter((k) => k !== 'modes')
                  .map((k) => [k, num(f, k)]),
              );
              return api(
                '/tariffs',
                {
                  name: val(f, 'name'),
                  rules: {
                    ...rules,
                    modes: Object.fromEntries(
                      Object.keys(modes).map((m) => [
                        m,
                        { base: num(f, `${m}.base`), perKm: num(f, `${m}.perKm`) },
                      ]),
                    ),
                  },
                },
                'POST',
                key,
              );
            }}
          >
            <Field label="Nombre de la versión">
              <input name="name" required maxLength={120} />
            </Field>
            <p className="fine">
              Se usará para nuevas cotizaciones. Los precios y condiciones anteriores se conservan.
            </p>
            {Object.entries(modes).map(([m, label]) => (
              <div key={m}>
                <h3>{label}</h3>
                <div className="form-grid">
                  <Field label="Base USD">
                    <input
                      name={`${m}.base`}
                      type="number"
                      min="0"
                      step="0.01"
                      defaultValue={(current.rules.modes as Record<Mode, { base: number }>)[m as Mode].base}
                      required
                    />
                  </Field>
                  <Field label="Km adicional USD">
                    <input
                      name={`${m}.perKm`}
                      type="number"
                      min="0"
                      step="0.01"
                      defaultValue={(current.rules.modes as Record<Mode, { perKm: number }>)[m as Mode].perKm}
                      required
                    />
                  </Field>
                </div>
              </div>
            ))}
            <h3>Distancias, recargos y límites</h3>
            <div className="form-grid">
              {Object.entries(current.rules)
                .filter(([k]) => k !== 'modes')
                .map(([k, v]) => (
                  <Field label={ruleLabels[k] ?? k} key={k}>
                    <input
                      name={k}
                      type="number"
                      min="0"
                      step={
                        k === 'movementSpeedMetersPerSecond'
                          ? '0.01'
                          : k.includes('Minutes') || k.includes('Meters') || k.includes('Seconds')
                            ? '1'
                            : '0.01'
                      }
                      defaultValue={Number(v)}
                      required
                    />
                  </Field>
                ))}
            </div>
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
                <td>{z.modes.map((m) => modes[m]).join(', ')}</td>
                <td>{z.active ? 'Activa' : 'Inactiva'}</td>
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
        {loading && !data ? (
          <Loading />
        ) : data?.length ? (
          <Table headers={['Fecha', 'Tipo', 'Concepto', 'Importe', 'Pedido', '']}>
            {data.map((x) => (
              <tr key={x.id}>
                <td>{date(x.occurredAt)}</td>
                <td>{{ Income: 'Ingreso', Cost: 'Costo', Refund: 'Reembolso' }[x.kind]}</td>
                <td>{x.description}</td>
                <td className="mono">{money(x.signedAmount)}</td>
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
      <div className="detail-grid">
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
                  <td>{x.email}</td>
                  <td>
                    {{ Admin: 'Administrador', Dispatcher: 'Operador', Reader: 'Consulta' }[x.role] ?? x.role}
                  </td>
                  <td>
                    {x.active ? 'Activo' : 'Desactivado'}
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
