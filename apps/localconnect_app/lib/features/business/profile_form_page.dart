import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/location.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import 'forms.dart';
import 'providers.dart';

class ProfileFormPage extends ConsumerWidget {
  const ProfileFormPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final categories = ref.watch(categoriesProvider);
    return PageBody(
      title: 'Business profile',
      maxWidth: 620,
      children: [
        AsyncView(
          value: ref.watch(dashboardProvider),
          onRetry: () => ref.invalidate(dashboardProvider),
          data: (d) => AsyncView(
            value: categories,
            onRetry: () => ref.invalidate(categoriesProvider),
            data: (options) {
              final b = d.business;
              return ApiForm(
                submitLabel: b == null ? 'Submit for verification' : 'Save changes',
                fields: businessFields(options, b),
                fills: [businessLocationFill(ref.read(locationServiceProvider))],
                onSubmit: (v) async {
                  final body = businessBody(v);
                  final api = ref.read(apiClientProvider);
                  await (b == null ? api.post('/business/profile', body) : api.put('/business/profile', body));
                  ref.invalidate(dashboardProvider);
                  if (context.mounted) {
                    showMessage(context, 'Business profile saved');
                    context.go('/biz');
                  }
                },
              );
            },
          ),
        ),
      ],
    );
  }
}
