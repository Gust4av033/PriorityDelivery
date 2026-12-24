import { useState } from 'react';
import { api, date, localInput, money, utc } from './api';
import { Empty, ErrorBox, Field, Form, Loading, Modal, Table, num, useData, val } from './components';
import type { PageProps } from './Management';
import type { Courier, Order } from './types';

interface Vehicle {
  id: string;
  version: number;
  plate: string;
  model: string;
  status: string;
  capacityKg: number;
  maxLengthCm: number;
  maxWidthCm: number;
  maxHeightCm: number;
  odometerKm: number;
  maintenanceDueKm: number | null;
  maintenanceDueAt: string | null;
  maintenanceDue: boolean;
  notes: string;
}
interface VehicleLog {
  id: string;
  kind: string;
  odometerKm: number | null;
  liters: number | null;
  amount: number;
  occurredAt: string;
  description: string;
  actor: string;
}
const states: Record<string, string> = {
  Ready: 'Disponible',
  Maintenance: 'En mantenimiento',
  Retired: 'Retirado',
};
const kinds: Record<string, string> = {
  Fuel: 'Combustible',
  Maintenance: 'Mantenimiento',
  Expense: 'Otro gasto',
  Odometer: 'Lectura de kilometraje',
};
const optionalNumber = (f: FormData, k: string) => (val(f, k) === '' ? null : num(f, k));
export function Vehicles({ revision, refresh, canOperate }: PageProps) {
  const { data, error, loading } = useData<Vehicle[]>('/vehicles', revision);
  const couriers = useData<Courier[]>('/couriers', revision);
  const [edit, setEdit] = useState<Vehicle | null | undefined>();
  const [selected, setSelected] = useState<string>();
  return (
    <>
      <div className="section-toolbar">
        <p className="muted">Capacidad física, asignación y costos de cada vehículo.</p>
        {canOperate && (
          <button className="primary" onClick={() => setEdit(null)}>
            + Nuevo vehículo
          </button>
        )}
      </div>
      <ErrorBox message={error || couriers.error} />
      <section className="panel">
        {loading && !data ? (
          <Loading />
        ) : data?.length ? (
          <Table
            headers={[
              'Matrícula / modelo',
              'Estado',
              'Kilometraje',
              'Repartidor',
              'Mantenimiento',
              'Acciones',
            ]}
          >
            {data.map((v) => (
              <tr key={v.id}>
                <td>
                  <strong>{v.plate}</strong>
                  <small>
                    {v.model} · {v.capacityKg} kg
                  </small>
                </td>
                <td><span className={`badge vehicle-${v.status}`}>{states[v.status]}</span></td>
                <td>{v.odometerKm} km</td>
                <td>{couriers.data?.find((c) => c.vehicleId === v.id)?.name ?? 'Sin asignar'}</td>
                <td>
                  <span className={`badge ${v.maintenanceDue ? 'status-Incident' : ''}`}>
                    {v.maintenanceDue ? 'Vencido' : 'Sin vencimiento'}
                  </span>
                  <small>
                    {v.maintenanceDueKm ? `${v.maintenanceDueKm} km` : ''} {date(v.maintenanceDueAt)}
                  </small>
                </td>
                <td>
                  <div className="record-actions">
                    <button className="text-button" onClick={() => setSelected(v.id)}>Historial y gastos</button>
                    {canOperate && <button onClick={() => setEdit(v)}>Editar</button>}
                  </div>
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>Registra la motocicleta y valida su capacidad antes de asignarla.</Empty>
        )}
      </section>
      {selected && (
        <VehicleDetail
          id={selected}
          revision={revision}
          refresh={refresh}
          canOperate={canOperate}
          couriers={couriers.data ?? []}
        />
      )}
      {edit !== undefined && (
        <Modal title={edit ? 'Editar vehículo' : 'Nuevo vehículo'} onClose={() => setEdit(undefined)}>
          <Form
            onDone={() => {
              setEdit(undefined);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/vehicles${edit ? `/${edit.id}` : ''}`,
                {
                  version: edit?.version ?? 0,
                  plate: val(f, 'plate'),
                  model: val(f, 'model'),
                  status: val(f, 'status'),
                  capacityKg: num(f, 'capacityKg'),
                  maxLengthCm: num(f, 'maxLengthCm'),
                  maxWidthCm: num(f, 'maxWidthCm'),
                  maxHeightCm: num(f, 'maxHeightCm'),
                  odometerKm: num(f, 'odometerKm'),
                  maintenanceDueKm: optionalNumber(f, 'maintenanceDueKm'),
                  maintenanceDueAt: val(f, 'maintenanceDueAt') ? utc(val(f, 'maintenanceDueAt')) : null,
                  notes: val(f, 'notes'),
                },
                edit ? 'PUT' : 'POST',
                key,
              )
            }
          >
            <div className="form-grid">
              <Field label="Matrícula">
                <input name="plate" maxLength={30} required defaultValue={edit?.plate} />
              </Field>
              <Field label="Marca y modelo">
                <input name="model" maxLength={160} required defaultValue={edit?.model} />
              </Field>
              <Field label="Estado del vehículo">
                <select name="status" defaultValue={edit?.status ?? 'Ready'}>
                  {Object.entries(states).map(([v, t]) => (
                    <option value={v} key={v}>
                      {t}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="Kilometraje inicial (km)">
                <input
                  name="odometerKm"
                  type="number"
                  min="0"
                  max="10000000"
                  step="0.01"
                  defaultValue={edit?.odometerKm ?? 0}
                  readOnly={!!edit}
                  required
                />
              </Field>
              {[
                ['capacityKg', 'Carga máxima (kg)', 5],
                ['maxLengthCm', 'Largo útil (cm)', 38],
                ['maxWidthCm', 'Ancho útil (cm)', 28],
                ['maxHeightCm', 'Alto útil (cm)', 26],
              ].map(([name, label, initial]) => (
                <Field key={name} label={String(label)}>
                  <input
                    name={String(name)}
                    type="number"
                    min="0.01"
                    step="0.01"
                    required
                    defaultValue={edit?.[name as 'capacityKg'] ?? Number(initial)}
                  />
                </Field>
              ))}
              <Field label="Próximo mantenimiento (km)">
                <input
                  name="maintenanceDueKm"
                  type="number"
                  min="0.01"
                  step="0.01"
                  defaultValue={edit?.maintenanceDueKm ?? ''}
                />
              </Field>
              <Field label="Próximo mantenimiento · El Salvador">
                <input
                  name="maintenanceDueAt"
                  type="datetime-local"
                  defaultValue={edit?.maintenanceDueAt ? localInput(edit.maintenanceDueAt) : ''}
                />
              </Field>
            </div>
            <Field label="Observaciones del vehículo">
              <textarea name="notes" maxLength={1000} defaultValue={edit?.notes} />
            </Field>
            <p className="fine">
              Un vehículo fuera de servicio genera incidencia en sus pedidos activos. Los límites físicos
              siguen sujetos a validación del contenedor, motocicleta y seguro.
            </p>
          </Form>
        </Modal>
      )}
    </>
  );
}
function VehicleDetail({
  id,
  revision,
  refresh,
  canOperate,
  couriers,
}: {
  id: string;
  revision: number;
  refresh: () => void;
  canOperate: boolean;
  couriers: Courier[];
}) {
  const { data, error } = useData<{ vehicle: Vehicle; logs: VehicleLog[] }>(`/vehicles/${id}`, revision);
  const orders = useData<{ items: Order[] }>('/orders', revision);
  if (!data) return <ErrorBox message={error} />;
  const v = data.vehicle;
  return (
    <section className="panel">
      <h2>{v.plate} · Historial de uso y gastos</h2>
      <ErrorBox message={error || orders.error} />
      {data.logs.length ? (
        <Table headers={['Fecha', 'Tipo', 'Descripción', 'Kilometraje', 'Litros', 'Costo']}>
          {data.logs.map((l) => (
            <tr key={l.id}>
              <td>{date(l.occurredAt)}</td>
              <td>{kinds[l.kind]}</td>
              <td>
                {l.description}
                <small>{l.actor}</small>
              </td>
              <td>{l.odometerKm ?? '—'}</td>
              <td>{l.liters ?? '—'}</td>
              <td>{money(l.amount)}</td>
            </tr>
          ))}
        </Table>
      ) : (
        <Empty>Sin movimientos registrados.</Empty>
      )}
      {canOperate && (
        <div className="detail-grid">
          <details>
            <summary>Registrar combustible, mantenimiento o gasto</summary>
            <Form
              key={`${id}-${v.version}`}
              label="Registrar movimiento del vehículo"
              onDone={refresh}
              onSubmit={(f, key) =>
                api(
                  `/vehicles/${id}/logs`,
                  {
                    version: v.version,
                    kind: val(f, 'kind'),
                    odometerKm: optionalNumber(f, 'odometerKm'),
                    liters: optionalNumber(f, 'liters'),
                    amount: num(f, 'amount'),
                    occurredAt: utc(val(f, 'occurredAt')),
                    description: val(f, 'description'),
                    orderId: val(f, 'orderId') || null,
                    nextMaintenanceKm: optionalNumber(f, 'nextMaintenanceKm'),
                    nextMaintenanceAt: val(f, 'nextMaintenanceAt') ? utc(val(f, 'nextMaintenanceAt')) : null,
                  },
                  'POST',
                  key,
                )
              }
            >
              <Field label="Tipo de movimiento del vehículo">
                <select name="kind">
                  {Object.entries(kinds).map(([k, t]) => (
                    <option value={k} key={k}>
                      {t}
                    </option>
                  ))}
                </select>
              </Field>
              <div className="form-grid">
                <Field label="Lectura de odómetro (opcional)">
                  <input name="odometerKm" type="number" min={v.odometerKm} step="0.01" />
                </Field>
                <Field label="Litros (solo combustible)">
                  <input name="liters" type="number" min="0.01" step="0.01" />
                </Field>
                <Field label="Costo USD">
                  <input name="amount" type="number" min="0" step="0.01" required />
                </Field>
                <Field label="Fecha del movimiento · El Salvador">
                  <input name="occurredAt" type="datetime-local" defaultValue={localInput()} required />
                </Field>
              </div>
              <Field label="Concepto del gasto o lectura">
                <input name="description" maxLength={1000} required />
              </Field>
              <Field label="Imputar a un pedido (opcional)">
                <select name="orderId">
                  <option value="">Gasto general del vehículo</option>
                  {orders.data?.items
                    .filter((o) => o.vehicleId === id)
                    .map((o) => (
                      <option key={o.id} value={o.id}>
                        {o.reference} · {o.recipientName}
                      </option>
                    ))}
                </select>
              </Field>
              <Field label="Después del mantenimiento: próximo kilometraje">
                <input name="nextMaintenanceKm" type="number" min="0" step="0.01" />
              </Field>
              <Field label="Después del mantenimiento: próxima fecha">
                <input name="nextMaintenanceAt" type="datetime-local" />
              </Field>
              <p className="fine">
                El costo se registra una sola vez en Finanzas. Una lectura de odómetro utiliza costo cero.
              </p>
            </Form>
          </details>
          <details>
            <summary>Asignar al perfil de un repartidor</summary>
            <Form
              label="Asignar vehículo"
              onDone={refresh}
              onSubmit={(f, key) => {
                const c = couriers.find((x) => x.id === val(f, 'courierId'));
                if (!c) throw new Error('Selecciona un repartidor.');
                return api(`/couriers/${c.id}/vehicle`, { version: c.version, vehicleId: id }, 'POST', key);
              }}
            >
              <Field label="Perfil del repartidor">
                <select name="courierId" required>
                  <option value="">Seleccionar…</option>
                  {couriers.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name}
                    </option>
                  ))}
                </select>
              </Field>
              <p className="fine">
                No se cambia el vehículo de un perfil con servicios comprometidos. La capacidad y el
                mantenimiento se comprueban al confirmar pedidos.
              </p>
            </Form>
          </details>
        </div>
      )}
    </section>
  );
}
