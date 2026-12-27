import '../../core/location.dart';
import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/widgets/form.dart';
import 'package:material_ui/material_ui.dart';

/// Listing fields shared by the owner's profile form and the administrator's.
List<FieldSpec> businessFields(List<Category> categories, Business? b) => [
  FieldSpec('name', 'Business name', initial: b?.name ?? '', required: true),
  FieldSpec(
    'categoryId',
    'Category',
    initial: '${b?.categoryId ?? ''}',
    required: true,
    choices: {
      for (final c in categories)
        if (c.isActive || c.id == b?.categoryId) '${c.id}': c.name,
    },
  ),
  FieldSpec('description', 'Description', initial: b?.description ?? '', required: true, lines: 4),
  FieldSpec('city', 'Town or city', initial: b?.city ?? '', required: true),
  FieldSpec('address', 'Street address or area', initial: b?.address ?? ''),
  FieldSpec('phone', 'Business phone', initial: b?.phone ?? '', keyboard: TextInputType.phone),
  FieldSpec('email', 'Business email', initial: b?.email ?? '', keyboard: TextInputType.emailAddress),
  FieldSpec('website', 'Website', initial: b?.website ?? '', keyboard: TextInputType.url, hint: 'https://'),
  FieldSpec('openingHours', 'Opening hours', initial: b?.openingHours ?? ''),
  FieldSpec('latitude', 'Latitude (optional, for nearby search)', initial: '${b?.latitude ?? ''}', keyboard: _decimal),
  FieldSpec('longitude', 'Longitude (optional)', initial: '${b?.longitude ?? ''}', keyboard: _decimal),
];

const _decimal = TextInputType.numberWithOptions(decimal: true, signed: true);

/// Fills the coordinates from the device, for someone standing at the business.
FormFill businessLocationFill(LocationService location) =>
    FormFill('Use my current location as the business location', Icons.my_location, () async {
      final p = await location.current();
      return {'latitude': '${p.latitude}', 'longitude': '${p.longitude}'};
    });

Map<String, dynamic> businessBody(Map<String, String> v) {
  double? coordinate(String name) {
    final text = v[name]!.trim();
    if (text.isEmpty) return null;
    return double.tryParse(text) ?? (throw ApiException('Enter the $name as a number, such as -33.958.'));
  }

  return {...v, 'categoryId': int.parse(v['categoryId']!), 'latitude': coordinate('latitude'), 'longitude': coordinate('longitude')};
}

List<FieldSpec> itemFields(Item? item) => [
  FieldSpec('type', 'Type', initial: item?.type ?? 'Service', required: true, choices: const {'Service': 'Service', 'Product': 'Product'}),
  FieldSpec('name', 'Name', initial: item?.name ?? '', required: true),
  FieldSpec('description', 'Description', initial: item?.description ?? '', lines: 3),
  FieldSpec(
    'price',
    'Price in rand (blank for on request)',
    initial: item?.price?.toStringAsFixed(2) ?? '',
    keyboard: TextInputType.number,
  ),
  FieldSpec('unit', 'Unit, e.g. hour or item', initial: item?.unit ?? ''),
  FieldSpec(
    'isActive',
    'Visibility',
    initial: '${item?.isActive ?? true}',
    required: true,
    choices: const {'true': 'Published', 'false': 'Paused'},
  ),
];

Map<String, dynamic> itemBody(Map<String, String> v) {
  final price = v['price']!.trim().replaceAll(',', '.');
  final parsed = double.tryParse(price);
  if (price.isNotEmpty && parsed == null) {
    throw const ApiException('Enter the price as a number.');
  }
  return {...v, 'price': parsed, 'isActive': v['isActive'] == 'true'};
}
