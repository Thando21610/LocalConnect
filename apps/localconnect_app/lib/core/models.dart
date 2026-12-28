/// Client-side views of the API's DTOs.
library;

typedef Json = Map<String, dynamic>;

DateTime _date(Object? value) => DateTime.parse(value! as String).toLocal();
double _num(Object? value) => (value! as num).toDouble();
List<T> _list<T>(Object? value, T Function(Json) parse) => [for (final item in value! as List) parse(item as Json)];

enum Role {
  customer('Customer'),
  businessOwner('BusinessOwner'),
  admin('Admin');

  const Role(this.wire);
  final String wire;

  static Role parse(String value) => values.firstWhere((r) => r.wire == value);
}

class User {
  User.fromJson(Json j)
      : id = j['id'] as String,
        email = j['email'] as String,
        displayName = j['displayName'] as String,
        phone = j['phone'] as String?,
        role = Role.parse(j['role'] as String),
        isSuspended = j['isSuspended'] as bool,
        isDeleted = j['isDeleted'] as bool? ?? false;

  final String id;
  final String email;
  final String displayName;
  final String? phone;
  final Role role;
  final bool isSuspended;
  final bool isDeleted;
}

class Category {
  Category.fromJson(Json j)
      : id = j['id'] as int,
        name = j['name'] as String,
        isActive = j['isActive'] as bool,
        businessCount = j['businessCount'] as int?;

  final int id;
  final String name;
  final bool isActive;

  /// Only sent to administrators.
  final int? businessCount;
}

class Business {
  Business.fromJson(Json j)
      : id = j['id'] as String,
        categoryId = j['categoryId'] as int,
        category = j['category'] as String,
        name = j['name'] as String,
        description = j['description'] as String,
        city = j['city'] as String,
        address = j['address'] as String?,
        phone = j['phone'] as String?,
        email = j['email'] as String?,
        website = j['website'] as String?,
        openingHours = j['openingHours'] as String?,
        status = j['status'] as String,
        statusReason = j['statusReason'] as String?,
        latitude = (j['latitude'] as num?)?.toDouble(),
        longitude = (j['longitude'] as num?)?.toDouble(),
        isArchived = j['isArchived'] as bool? ?? false,
        featured = j['featured'] as bool? ?? false,
        distanceKm = (j['distanceKm'] as num?)?.toDouble();

  final String id;
  final int categoryId;
  final String category;
  final String name;
  final String description;
  final String city;
  final String? address;
  final String? phone;
  final String? email;
  final String? website;
  final String? openingHours;
  final String status;
  final String? statusReason;
  final double? latitude;
  final double? longitude;
  final bool isArchived;
  final bool featured;

  /// Only set on nearby results.
  final double? distanceKm;
}

class Paged<T> {
  Paged.fromJson(Json j, T Function(Json) parse)
      : items = _list(j['items'], parse),
        page = j['pageNumber'] as int,
        pageSize = j['pageSize'] as int,
        total = j['total'] as int;

  final List<T> items;
  final int page;
  final int pageSize;
  final int total;

  bool get hasMore => page * pageSize < total;
}

class Item {
  Item.fromJson(Json j)
      : id = j['id'] as String,
        type = j['type'] as String,
        name = j['name'] as String,
        description = j['description'] as String?,
        price = (j['price'] as num?)?.toDouble(),
        unit = j['unit'] as String?,
        isActive = j['isActive'] as bool;

  final String id;
  final String type;
  final String name;
  final String? description;
  final double? price;
  final String? unit;
  final bool isActive;
}

class BusinessDetail {
  BusinessDetail.fromJson(Json j)
      : business = Business.fromJson(j['business'] as Json),
        items = _list(j['items'], Item.fromJson);

  final Business business;
  final List<Item> items;
}

class EnquirySummary {
  EnquirySummary.fromJson(Json j)
      : id = j['id'] as String,
        businessId = j['businessId'] as String,
        businessName = j['businessName'] as String,
        customerName = j['customerName'] as String,
        subject = j['subject'] as String,
        status = j['status'] as String,
        updatedAt = _date(j['updatedAt']);

  final String id;
  final String businessId;
  final String businessName;
  final String customerName;
  final String subject;
  final String status;
  final DateTime updatedAt;
}

class Message {
  Message.fromJson(Json j)
      : senderId = j['senderId'] as String,
        senderName = j['senderName'] as String,
        body = j['body'] as String,
        createdAt = _date(j['createdAt']);

  final String senderId;
  final String senderName;
  final String body;
  final DateTime createdAt;
}

class QuoteLine {
  QuoteLine.fromJson(Json j)
      : description = j['description'] as String,
        quantity = _num(j['quantity']),
        unitPrice = _num(j['unitPrice']),
        lineTotal = _num(j['lineTotal']);

  final String description;
  final double quantity;
  final double unitPrice;
  final double lineTotal;
}

class Quote {
  Quote.fromJson(Json j)
      : id = j['id'] as String,
        enquiryId = j['enquiryId'] as String,
        subject = j['subject'] as String,
        businessName = j['businessName'] as String,
        customerName = j['customerName'] as String,
        status = j['status'] as String,
        total = _num(j['total']),
        validUntil = _date(j['validUntil']),
        notes = j['notes'] as String?,
        responseComment = j['responseComment'] as String?,
        lines = _list(j['lines'], QuoteLine.fromJson);

  final String id;
  final String enquiryId;
  final String subject;
  final String businessName;
  final String customerName;
  final String status;
  final double total;
  final DateTime validUntil;
  final String? notes;
  final String? responseComment;
  final List<QuoteLine> lines;
}

class EnquiryDetail {
  EnquiryDetail.fromJson(Json j)
      : enquiry = EnquirySummary.fromJson(j['enquiry'] as Json),
        itemName = j['itemName'] as String?,
        messages = _list(j['messages'], Message.fromJson),
        quotes = _list(j['quotes'], Quote.fromJson);

  final EnquirySummary enquiry;
  final String? itemName;
  final List<Message> messages;
  final List<Quote> quotes;
}

class Dashboard {
  Dashboard.fromJson(Json j)
      : business = j['business'] == null ? null : Business.fromJson(j['business'] as Json),
        activeItems = j['activeItems'] as int,
        newEnquiries = j['newEnquiries'] as int,
        openEnquiries = j['openEnquiries'] as int,
        draftQuotes = j['draftQuotes'] as int,
        awaitingResponse = j['awaitingResponse'] as int,
        acceptedQuotes = j['acceptedQuotes'] as int,
        acceptedValue = _num(j['acceptedValue']);

  final Business? business;
  final int activeItems;
  final int newEnquiries;
  final int openEnquiries;
  final int draftQuotes;
  final int awaitingResponse;
  final int acceptedQuotes;
  final double acceptedValue;
}

class AdminSummary {
  AdminSummary.fromJson(Json j)
      : users = j['users'] as int,
        pending = j['pendingBusinesses'] as int,
        verified = j['verifiedBusinesses'] as int,
        suspended = j['suspendedBusinesses'] as int,
        enquiries = j['enquiries'] as int,
        quotes = j['quotes'] as int,
        openReports = j['openReports'] as int;

  final int users;
  final int pending;
  final int verified;
  final int suspended;
  final int enquiries;
  final int quotes;
  final int openReports;
}

class Report {
  Report.fromJson(Json j)
      : id = j['id'] as String,
        businessName = j['businessName'] as String,
        reason = j['reason'] as String,
        status = j['status'] as String,
        resolution = j['resolution'] as String?;

  final String id;
  final String businessName;
  final String reason;
  final String status;
  final String? resolution;
}

class AuditEntry {
  AuditEntry.fromJson(Json j)
      : actorEmail = j['actorEmail'] as String,
        action = j['action'] as String,
        detail = j['detail'] as String?,
        createdAt = _date(j['createdAt']);

  final String actorEmail;
  final String action;
  final String? detail;
  final DateTime createdAt;
}

class AdminUserDetail {
  AdminUserDetail.fromJson(Json j)
      : user = User.fromJson(j['user'] as Json),
        businessId = j['businessId'] as String?,
        businessName = j['businessName'] as String?,
        enquiries = j['enquiries'] as int,
        quotes = j['quotes'] as int;

  final User user;
  final String? businessId;
  final String? businessName;
  final int enquiries;
  final int quotes;
}

class AdminBusinessDetail {
  AdminBusinessDetail.fromJson(Json j)
      : business = Business.fromJson(j['business'] as Json),
        owner = User.fromJson(j['owner'] as Json),
        items = _list(j['items'], Item.fromJson),
        enquiries = j['enquiries'] as int,
        quotes = j['quotes'] as int;

  final Business business;
  final User owner;
  final List<Item> items;
  final int enquiries;
  final int quotes;
}

class Plan {
  Plan.fromJson(Json j)
      : id = j['id'] as int,
        name = j['name'] as String,
        description = j['description'] as String?,
        priceZar = _num(j['priceZar']),
        periodDays = j['periodDays'] as int,
        maxCatalogueItems = j['maxCatalogueItems'] as int?,
        featured = j['featured'] as bool,
        isActive = j['isActive'] as bool;

  final int id;
  final String name;
  final String? description;
  final double priceZar;
  final int periodDays;
  final int? maxCatalogueItems;
  final bool featured;
  final bool isActive;
}

class BillingSettings {
  BillingSettings.fromJson(Json j)
      : configured = j['configured'] as bool,
        accountName = j['accountName'] as String?,
        bankName = j['bankName'] as String?,
        accountNumber = j['accountNumber'] as String?,
        branchCode = j['branchCode'] as String?,
        instructions = j['instructions'] as String?,
        freeItemLimit = j['freeItemLimit'] as int?;

  final bool configured;
  final String? accountName;
  final String? bankName;
  final String? accountNumber;
  final String? branchCode;
  final String? instructions;
  final int? freeItemLimit;
}

class Payment {
  Payment.fromJson(Json j)
      : id = j['id'] as String,
        businessName = j['businessName'] as String,
        reference = j['reference'] as String,
        planName = j['planName'] as String,
        amountZar = _num(j['amountZar']),
        periodDays = j['periodDays'] as int,
        status = j['status'] as String,
        proofFileName = j['proofFileName'] as String?,
        createdAt = _date(j['createdAt']),
        reviewNote = j['reviewNote'] as String?;

  final String id;
  final String businessName;
  final String reference;
  final String planName;
  final double amountZar;
  final int periodDays;
  final String status;
  final String? proofFileName;
  final DateTime createdAt;
  final String? reviewNote;
}

class Subscription {
  Subscription.fromJson(Json j)
      : planName = j['planName'] as String,
        startsAt = _date(j['startsAt']),
        endsAt = _date(j['endsAt']),
        active = j['active'] as bool;

  final String planName;
  final DateTime startsAt;
  final DateTime endsAt;
  final bool active;
}

class BillingOverview {
  BillingOverview.fromJson(Json j)
      : settings = BillingSettings.fromJson(j['settings'] as Json),
        plans = _list(j['plans'], Plan.fromJson),
        maxCatalogueItems = (j['entitlements'] as Json)['maxCatalogueItems'] as int?,
        catalogueItems = (j['entitlements'] as Json)['catalogueItems'] as int,
        featured = (j['entitlements'] as Json)['featured'] as bool,
        subscriptions = _list(j['subscriptions'], Subscription.fromJson),
        payments = _list(j['payments'], Payment.fromJson);

  final BillingSettings settings;
  final List<Plan> plans;
  final int? maxCatalogueItems;
  final int catalogueItems;
  final bool featured;
  final List<Subscription> subscriptions;
  final List<Payment> payments;
}

class AssistantAnswer {
  AssistantAnswer.fromJson(Json j)
      : usedAi = j['usedAi'] as bool,
        message = j['message'] as String,
        businesses = _list(j['businesses'], Business.fromJson);

  final bool usedAi;
  final String message;
  final List<Business> businesses;
}
