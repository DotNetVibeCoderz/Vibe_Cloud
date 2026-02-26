# Detailed API Documentation IDCloudHost

Dokumentasi ini dirangkum langsung dari raw HTML https://api.idcloudhost.com/ menggunakan HttpClient di C#.

## 1. Authentication
*   **Method**: API Key melalui header.
*   **Header**: `apikey: YOUR_API_TOKEN`

---

## 2. User Management
### Get User Info
*   **Endpoint**: `GET /v1/user-resource/user`
*   **Return**: Objek user (`id`, `name`, `profile_data`).
### Modify Profile Info
*   **Endpoint**: `PATCH /v1/user-resource/user/profile`
*   **Input (Form)**: `first_name`, `last_name`, `phone_number`, `personal_id_number`.
### SSH Keys
*   **List**: `GET /v1/user-resource/ssh_keys`
*   **Create**: `POST /v1/user-resource/ssh_keys` (Body: `name`, `public_key`).
*   **Delete**: `DELETE /v1/user-resource/ssh_keys/{uuid}`.

---

## 3. Virtual Machine (VM)
### Create VM
*   **Endpoint**: `POST /v1/user-resource/vm`
*   **Input (Form)**: `name`, `os_name`, `os_version`, `disks`, `vcpu`, `ram`, `username`, `password`, `billing_account_id`, `network_uuid`.
*   **Return**: Objek VM (`uuid`, `status`, `mac`, `private_ipv4`).
### VM Operations
*   **Start**: `POST /v1/user-resource/vm/start`
*   **Stop**: `POST /v1/user-resource/vm/stop` (Param: `uuid`, `force`).
*   **Reinstall**: `POST /v1/user-resource/vm/reinstall` (Param: `uuid`, `os_name`, `os_version`).
*   **Clone**: `POST /v1/user-resource/vm/clone` (Param: `uuid`, `name`).
### List VMs
*   **Endpoint**: `GET /v1/user-resource/vm/list`

---

## 4. Block Storage
### Create Disk
*   **Endpoint**: `POST /v1/storage/disks`
*   **Input**: `billing_account_id`, `display_name`, `size_gb`, `source_image_type` (OS_BASE, DISK, SNAPSHOT, EMPTY).
### Attach/Detach Disk
*   **Attach**: `POST /v1/user-resource/vm/storage/attach` (Param: `uuid`, `storage_uuid`).
*   **Detach**: `POST /v1/user-resource/vm/storage/detach` (Param: `uuid`, `storage_uuid`).
### Delete Disk
*   **Endpoint**: `DELETE /v1/storage/disks/{disk_uuid}`

---

## 5. Object Storage (S3)
### Create Bucket
*   **Endpoint**: `PUT /v1/storage/bucket`
*   **Input**: `name`, `billing_account_id`.
### Get S3 User Credentials
*   **Endpoint**: `GET /v1/storage/user`
*   **Return**: `s3Credentials` berisi `accessKey` dan `secretKey`.

---

## 6. Networking
### Private Network
*   **List**: `GET /v1/network/networks`
*   **Create**: `POST /v1/network/network` (Param: `name`).
### Floating IP
*   **Create**: `POST /v1/network/ip_addresses` (Param: `name`, `billing_account_id`).
*   **Assign**: `POST /v1/network/ip_addresses/{ip}/assign` (Body: `vm_uuid`).
*   **Unassign**: `POST /v1/network/ip_addresses/{ip}/unassign`.

---

## 7. Firewall
### Create Firewall
*   **Endpoint**: `POST /v1/network/firewalls`
*   **Input (JSON)**:
    ```json
    {
      "display_name": "string",
      "rules": [{
        "protocol": "tcp/udp/icmp",
        "direction": "inbound/outbound",
        "port_start": 80,
        "port_end": 80,
        "endpoint_spec_type": "any/ip_prefixes",
        "endpoint_spec": ["CIDR"]
      }]
    }
    ```
### Assign to VM
*   **Endpoint**: `POST /v1/network/firewalls/{uuid}/vms?vm_uuid={vm_uuid}`

---

## 8. Network Load Balancer
### Create LB
*   **Endpoint**: `POST /v1/network/load_balancers`
*   **Input (JSON)**: `display_name`, `billing_account_id`, `network_uuid`, `rules`, `targets`.
### Add LB Target
*   **Endpoint**: `POST /v1/network/load_balancers/{uuid}/targets`
*   **Input**: `target_uuid` (VM UUID), `target_type` ("vm").

---

## 9. Billing & Payment
### Billing Account
*   **List**: `GET /v1/payment/billing_account/list`
*   **Details**: `GET /v1/payment/billing_account?billing_account_id={id}`
### Invoices
*   **List**: `GET /v1/payment/invoice/list`
*   **Pay Invoice**: `POST /v1/payment/pay_invoice` (Param: `invoice_id`).
### Credit
*   **Buy Credit**: `POST /v1/payment/credit/buy` (Param: `amount`, `payment_object_id`).

---

## 10. Managed Services
### Create Package
*   **Endpoint**: `POST /v1/user-resource/service/package`
*   **Input (JSON)**: `service` (postgresql/mariadb), `version`, `vm_cpu`, `vm_ram`, `vm_disk_gb`, `is_multi_node`.
### Secrets & Whitelist
*   **Get Secrets**: `GET /v1/user-resource/service/package/{uuid}/secrets` (Return: password).
*   **Whitelist IP**: `POST /v1/user-resource/service/package/{uuid}/whitelist_addresses` (Body: `ip_address`).
