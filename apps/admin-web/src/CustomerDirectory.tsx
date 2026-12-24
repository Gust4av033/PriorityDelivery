import { useState } from 'react';
import { api, date, money, localInput, utc } from './api';
import { Empty, ErrorBox, Field, Form, Loading, Modal, Table, useData, val } from './components';
import type { Customer } from './types';

interface Contact {
  id: string;
  version: number;
  role: string;
  name: string;
  phone: string;
  email: string | null;
  notes: string;
  active: boolean;
}
interface Address {
  id: string;
  version: number;
  label: string;
  address: string;
  latitude: number;
  longitude: number;
  instructions: string;
  active: boolean;
}
interface PastOrder {
  id: string;
  reference: string;
  status: string;
  createdAt: string;
  acceptedTotal: number | null;
  mode: string;
  recipientName: string;
}
export interface CustomerDetails {
  version: number;
  defaultPickupAddressId: string | null;
  defaultDeliveryAddressId: string | null;
  contacts: Contact[];
  addresses: Address[];
  totalOrders: number;
}
const contactRoles: Record<string, string> = {
  Sender: 'Remitente',
  Recipient: 'Destinatario',
  Billing: 'Facturación',
  Other: 'Otro',
};
const orderStatuses: Record<string, string> = {
  Requested: 'Solicitado',
  Quoted: 'Cotizado',
  PendingConfirmation: 'Pendiente',
  Scheduled: 'Programado',
  Confirmed: 'Confirmado',
  ToPickup: 'En camino a recoger',
  AtPickup: 'En recolección',
  Collected: 'Recolectado',
  InTransit: 'En tránsito',
  AtDelivery: 'En entrega',
  Delivered: 'Entregado',
  Incident: 'Incidencia',
  Returning: 'En devolución',
  Returned: 'Devuelto',
  Cancelled: 'Cancelado',
};

export function CustomerDirectory({
  customer,
  revision,
  refresh,
  canOperate,
  onOrder,
}: {
  customer: Pick<Customer, 'id' | 'name'>;
  revision: number;
  refresh: () => void;
  canOperate: boolean;
  onOrder?: (id: string) => void;
}) {
  const [contact, setContact] = useState<Contact | null>(null);
  const [newContact, setNewContact] = useState(false);
  const [address, setAddress] = useState<Address | null>(null);
  const [newAddress, setNewAddress] = useState(false);
  const details = useData<CustomerDetails>(`/customers/${customer.id}/details`, revision);
  const history = useData<{ total: number; items: PastOrder[] }>(
    onOrder ? `/orders?customerId=${customer.id}&page=1` : null,
    revision,
  );
  return (
    <>
      <div className="section-toolbar">
        <span>
          {customer.name} · {details.data?.totalOrders ?? 0} pedidos registrados
        </span>
        <div>
          {canOperate && (
            <>
              <button
                onClick={() => {
                  setContact(null);
                  setNewContact(true);
                }}
              >
                Agregar contacto
              </button>{' '}
              <button
                onClick={() => {
                  setAddress(null);
                  setNewAddress(true);
                }}
              >
                Agregar dirección
              </button>
            </>
          )}
        </div>
      </div>
      <ErrorBox message={details.error || history.error} />
      <section className="panel">
        <h3>Contactos</h3>
        {details.loading && !details.data ? (
          <Loading />
        ) : details.data?.contacts.length ? (
          <Table headers={['Rol', 'Nombre', 'Teléfono', 'Correo', 'Estado', '']}>
            {details.data.contacts.map((x) => (
              <tr key={x.id}>
                <td>{contactRoles[x.role]}</td>
                <td>
                  {x.name}
                  <small>{x.notes}</small>
                </td>
                <td>{x.phone}</td>
                <td>{x.email || '—'}</td>
                <td>{x.active ? 'Activo' : 'Inactivo'}</td>
                <td>
                  {canOperate && (
                    <button
                      onClick={() => {
                        setNewContact(false);
                        setContact(x);
                      }}
                    >
                      Editar
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>Sin contactos adicionales.</Empty>
        )}
      </section>
      <section className="panel">
        <h3>Direcciones</h3>
        {details.data?.addresses.length ? (
          <Table headers={['Etiqueta', 'Dirección', 'Coordenadas', 'Instrucciones', 'Estado', '']}>
            {details.data.addresses.map((x) => (
              <tr key={x.id}>
                <td>{x.label}</td>
                <td>{x.address}</td>
                <td className="mono">
                  {x.latitude.toFixed(5)}, {x.longitude.toFixed(5)}
                </td>
                <td>{x.instructions || '—'}</td>
                <td>{x.active ? 'Activa' : 'Inactiva'}</td>
                <td>
                  {canOperate && (
                    <button
                      onClick={() => {
                        setNewAddress(false);
                        setAddress(x);
                      }}
                    >
                      Editar
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>Sin direcciones guardadas.</Empty>
        )}
      </section>
      {canOperate && details.data && details.data.addresses.some((entry) => entry.active) && (
        <section className="panel">
          <h3>Direcciones predeterminadas</h3>
          <Form
            key={details.data.version}
            label="Guardar direcciones predeterminadas"
            onDone={refresh}
            onSubmit={(f, key) =>
              api(
                `/customers/${customer.id}/default-addresses`,
                {
                  version: details.data!.version,
                  pickupAddressId: val(f, 'pickup') || null,
                  deliveryAddressId: val(f, 'delivery') || null,
                },
                'PUT',
                key,
              )
            }
          >
            <div className="form-grid">
              {(
                [
                  ['pickup', 'Recolección predeterminada', details.data.defaultPickupAddressId],
                  ['delivery', 'Entrega predeterminada', details.data.defaultDeliveryAddressId],
                ] as const
              ).map(([name, label, selected]) => (
                <Field key={name} label={label}>
                  <select name={name} defaultValue={selected ?? ''}>
                    <option value="">Sin preferencia</option>
                    {details
                      .data!.addresses.filter((entry) => entry.active)
                      .map((entry) => (
                        <option value={entry.id} key={entry.id}>
                          {entry.label} · {entry.address}
                        </option>
                      ))}
                  </select>
                </Field>
              ))}
            </div>
          </Form>
        </section>
      )}
      {onOrder && (
        <section className="panel">
          <h3>Historial de pedidos</h3>
          {history.data?.items.length ? (
            <Table headers={['Pedido', 'Fecha', 'Destinatario', 'Estado', 'Precio aceptado', '']}>
              {history.data.items.map((x) => (
                <tr key={x.id}>
                  <td className="mono">{x.reference}</td>
                  <td>{date(x.createdAt)}</td>
                  <td>{x.recipientName}</td>
                  <td>{orderStatuses[x.status]}</td>
                  <td>{money(x.acceptedTotal)}</td>
                  <td>
                    <button onClick={() => onOrder(x.id)}>Abrir</button>
                  </td>
                </tr>
              ))}
            </Table>
          ) : (
            <Empty>Sin pedidos históricos.</Empty>
          )}
          {history.data && history.data.total > history.data.items.length && (
            <p className="fine">Mostrando los 50 pedidos más recientes de {history.data.total}.</p>
          )}
        </section>
      )}
      {(newContact || contact) && (
        <Modal
          title={contact ? 'Editar contacto' : 'Nuevo contacto'}
          onClose={() => {
            setContact(null);
            setNewContact(false);
          }}
        >
          <Form
            label="Guardar contacto"
            onDone={() => {
              setContact(null);
              setNewContact(false);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/customers/${customer.id}/contacts${contact ? `/${contact.id}` : ''}`,
                {
                  version: contact?.version ?? 0,
                  role: val(f, 'role'),
                  name: val(f, 'name'),
                  phone: val(f, 'phone'),
                  email: val(f, 'email') || null,
                  notes: val(f, 'notes'),
                  active: f.get('active') === 'on',
                },
                contact ? 'PUT' : 'POST',
                key,
              )
            }
          >
            <Field label="Rol del contacto">
              <select name="role" defaultValue={contact?.role ?? 'Other'}>
                {Object.entries(contactRoles).map(([k, v]) => (
                  <option value={k} key={k}>
                    {v}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="Nombre">
              <input name="name" required maxLength={160} defaultValue={contact?.name} />
            </Field>
            <div className="form-grid">
              <Field label="Teléfono">
                <input name="phone" required maxLength={40} defaultValue={contact?.phone} />
              </Field>
              <Field label="Correo (opcional)">
                <input name="email" type="email" defaultValue={contact?.email ?? ''} />
              </Field>
            </div>
            <Field label="Notas">
              <textarea name="notes" maxLength={1000} defaultValue={contact?.notes} />
            </Field>
            <label className="check">
              <input type="checkbox" name="active" defaultChecked={contact?.active ?? true} />
              <span>Contacto activo</span>
            </label>
          </Form>
        </Modal>
      )}
      {(newAddress || address) && (
        <Modal
          title={address ? 'Editar dirección' : 'Nueva dirección'}
          onClose={() => {
            setAddress(null);
            setNewAddress(false);
          }}
        >
          <Form
            label="Guardar dirección"
            onDone={() => {
              setAddress(null);
              setNewAddress(false);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/customers/${customer.id}/addresses${address ? `/${address.id}` : ''}`,
                {
                  version: address?.version ?? 0,
                  label: val(f, 'label'),
                  address: val(f, 'address'),
                  latitude: Number(val(f, 'latitude')),
                  longitude: Number(val(f, 'longitude')),
                  instructions: val(f, 'instructions'),
                  active: f.get('active') === 'on',
                },
                address ? 'PUT' : 'POST',
                key,
              )
            }
          >
            <Field label="Etiqueta">
              <input name="label" required maxLength={160} defaultValue={address?.label} />
            </Field>
            <Field label="Dirección">
              <input name="address" required maxLength={1000} defaultValue={address?.address} />
            </Field>
            <div className="form-grid">
              <Field label="Latitud">
                <input
                  name="latitude"
                  type="number"
                  step="any"
                  min="-90"
                  max="90"
                  required
                  defaultValue={address?.latitude}
                />
              </Field>
              <Field label="Longitud">
                <input
                  name="longitude"
                  type="number"
                  step="any"
                  min="-180"
                  max="180"
                  required
                  defaultValue={address?.longitude}
                />
              </Field>
            </div>
            <Field label="Indicaciones de acceso">
              <textarea name="instructions" maxLength={1000} defaultValue={address?.instructions} />
            </Field>
            <label className="check">
              <input type="checkbox" name="active" defaultChecked={address?.active ?? true} />
              <span>Dirección activa</span>
            </label>
          </Form>
        </Modal>
      )}
    </>
  );
}
