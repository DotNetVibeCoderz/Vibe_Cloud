namespace BlazorCloud.Domain;

public enum OperationMode { Simulator, Real }

public enum ResourceStatus { Provisioning, Running, Stopped, Scaling, BackingUp, Error, Deleting, Degraded }

public enum DbEngine { PostgreSQL, MySQL, SQLServer, MongoDB, Redis, MariaDB }

public enum StorageProviderKind { FileSystem, AzureBlob, S3, MinIO }

public enum CloudProvider { OpenStack, BareMetal, Aws, Azure, Gcp }

public enum TicketStatus { Open, InProgress, WaitingCustomer, Resolved, Closed }

public enum TicketPriority { Low, Medium, High, Critical }

public enum ScriptLanguage { CSharp, Python, JavaScript }

public enum SimEventType { Info, Error, Downtime, Scaling, Failover, Backup, Security }

public enum GpuVendor { None, Nvidia, Amd }

public enum ChatRole { System, User, Assistant, Tool }

public enum PayProvider { Midtrans, Xendit, Stripe, PayPal, BankTransfer }

public enum PaymentStatus { Pending, Paid, Failed, Expired, Refunded }
