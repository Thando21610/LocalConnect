import 'package:file_selector/file_selector.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../auth/session.dart';

final billingProvider = FutureProvider.autoDispose<BillingOverview>((ref) {
  ref.watch(userIdProvider);
  return ref.watch(apiClientProvider).one('/business/billing', BillingOverview.fromJson);
});

typedef PickedFile = ({String name, List<int> bytes});

/// Lets the owner choose a proof of payment. Overridden in tests.
final proofPickerProvider = Provider<Future<PickedFile?> Function()>(
  (ref) => () async {
    final file = await openFile(
      acceptedTypeGroups: const [
        XTypeGroup(
          label: 'PDF or image',
          extensions: ['pdf', 'png', 'jpg', 'jpeg'],
          mimeTypes: ['application/pdf', 'image/png', 'image/jpeg'],
          uniformTypeIdentifiers: ['com.adobe.pdf', 'public.png', 'public.jpeg'],
        ),
      ],
    );
    return file == null ? null : (name: file.name, bytes: await file.readAsBytes());
  },
);
