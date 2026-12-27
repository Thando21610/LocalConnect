import 'package:go_router/go_router.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/models.dart';

class BusinessCard extends StatelessWidget {
  const BusinessCard(this.business, {super.key});

  final Business business;

  @override
  Widget build(BuildContext context) {
    return Card(
      clipBehavior: Clip.antiAlias,
      child: ListTile(
        contentPadding: const EdgeInsets.all(14),
        leading: KiteAvatar(name: business.name, size: 44),
        title: Text(business.name, style: const TextStyle(fontWeight: FontWeight.w700)),
        subtitle: Text(
          [
            [
              if (business.distanceKm != null) '${business.distanceKm} km away',
              if (business.featured) 'Featured',
              business.category,
              business.city,
            ].join(' · '),
            business.description,
          ].join('\n'),
          maxLines: 3,
          overflow: TextOverflow.ellipsis,
        ),
        trailing: const Icon(Icons.chevron_right),
        onTap: () => context.go('/businesses/${business.id}'),
      ),
    );
  }
}
